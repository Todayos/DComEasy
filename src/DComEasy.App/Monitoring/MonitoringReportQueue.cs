using System.Collections.Concurrent;
using System.Threading.Channels;
using System.Globalization;
using DComEasy.Core.Localization;
using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

public sealed class MonitoringReportQueue : IAsyncDisposable
{
    private readonly MonitoringEventStore _store;
    private readonly Func<MonitoringEventSnapshot, byte[]>? _pdfRenderer;
    private readonly Func<MonitoringEventSnapshot, byte[]>? _csvRenderer;
    private readonly Channel<Guid> _channel;
    private readonly ConcurrentDictionary<Guid, byte> _scheduled = new();
    private readonly CancellationTokenSource _stop = new();
    private Task? _worker;

    public MonitoringReportQueue(
        MonitoringEventStore store,
        Func<MonitoringEventSnapshot, byte[]>? pdfRenderer = null,
        Func<MonitoringEventSnapshot, byte[]>? csvRenderer = null,
        int capacity = 128)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        _pdfRenderer = pdfRenderer;
        _csvRenderer = csvRenderer;
        _channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(capacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait
        });
    }

    public Task StartAsync()
    {
        if (_worker is not null) return Task.CompletedTask;
        _worker = Task.Run(() => ConsumeAsync(_stop.Token));
        Refill();
        return Task.CompletedTask;
    }

    public bool Enqueue(Guid eventId)
    {
        if (eventId == Guid.Empty || !_scheduled.TryAdd(eventId, 0)) return false;
        if (_channel.Writer.TryWrite(eventId)) return true;
        _scheduled.TryRemove(eventId, out _);
        return false;
    }

    public bool Retry(Guid eventId) => Enqueue(eventId);

    public async Task StopAsync(bool drain = true)
    {
        if (!drain) _stop.Cancel();
        _channel.Writer.TryComplete();
        if (_worker is null) return;
        try { await _worker.ConfigureAwait(false); }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _stop.Cancel();
        _stop.Dispose();
    }

    private async Task ConsumeAsync(CancellationToken cancellationToken)
    {
        await foreach (var eventId in _channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            try { Generate(eventId); }
            catch (Exception exception)
            {
                try { _store.MarkFailed(eventId, exception.ToString()); }
                catch (Exception storeException) { Error?.Invoke(storeException); }
                Error?.Invoke(exception);
            }
            finally { _scheduled.TryRemove(eventId, out _); }
            if (!cancellationToken.IsCancellationRequested) Refill();
            HistoryChanged?.Invoke();
        }
    }

    public event Action? HistoryChanged;
    public event Action<Exception>? Error;

    private void Refill()
    {
        foreach (var entry in _store.ReadHistory(exception => Error?.Invoke(exception))
            .Where(entry => entry.State is MonitoringEventState.PendingReport or MonitoringEventState.PartiallyGenerated))
            Enqueue(entry.EventId);
    }

    private void Generate(Guid eventId)
    {
        var stored = _store.TryRead(eventId)
            ?? throw new FileNotFoundException($"Monitoring snapshot '{eventId:N}.snapshot.json' is missing.");
        if (stored.Index.State == MonitoringEventState.Completed) return;
        // A retry may run after a language switch with one of the two files already saved.
        var culture = CultureInfo.GetCultureInfo(LanguageCatalog.Resolve(stored.Index.ReportLanguage, UiText.Culture));
        var index = stored.Index with
        {
            State = MonitoringEventState.PendingReport, LastError = null, ReportLanguage = culture.Name
        };
        _store.UpdateIndex(index);
        try
        {
            var paths = ResolvePaths(stored);
            index = index with { EventDirectory = paths.EventDirectory };
            _store.UpdateIndex(index);
            var pdfPath = index.PdfPath;
            var csvPath = index.CsvPath;
            if (pdfPath is null || !File.Exists(pdfPath))
            {
                pdfPath = AtomicWrite(paths.PdfPath, _pdfRenderer?.Invoke(stored.Snapshot)
                    ?? MonitoringPdfReport.Render(stored.Snapshot, culture));
                index = index with { PdfPath = pdfPath, State = MonitoringEventState.PartiallyGenerated };
                _store.UpdateIndex(index);
            }
            if (csvPath is null || !File.Exists(csvPath))
            {
                csvPath = AtomicWrite(paths.CsvPath, _csvRenderer?.Invoke(stored.Snapshot)
                    ?? MonitoringCsvReport.Render(stored.Snapshot, culture));
                index = index with { CsvPath = csvPath, State = MonitoringEventState.PartiallyGenerated };
                _store.UpdateIndex(index);
            }
            _store.MarkCompleted(index with
            {
                State = MonitoringEventState.Completed,
                LastError = null,
                GeneratedAtUtc = DateTimeOffset.UtcNow
            });
        }
        catch (Exception exception)
        {
            _store.UpdateIndex(index with
            {
                State = MonitoringEventState.Failed,
                LastError = exception.ToString(),
                RetryCount = checked(index.RetryCount + 1)
            });
        }
    }

    private static MonitoringOutputPaths ResolvePaths(StoredMonitoringEvent stored)
    {
        var knownPath = stored.Index.PdfPath ?? stored.Index.CsvPath;
        if (knownPath is null && stored.Index.EventDirectory is { } reserved)
            return new MonitoringOutputPaths(reserved, Path.Combine(reserved, "监测报告.pdf"), Path.Combine(reserved, "采样数据.csv"));
        if (knownPath is null) return MonitoringOutputPath.CreateUnique(stored.Snapshot);
        var eventDirectory = Path.GetDirectoryName(knownPath)
                             ?? throw new InvalidOperationException("Stored report path has no directory.");
        return new MonitoringOutputPaths(eventDirectory,
            stored.Index.PdfPath ?? Path.Combine(eventDirectory, "监测报告.pdf"),
            stored.Index.CsvPath ?? Path.Combine(eventDirectory, "采样数据.csv"));
    }

    private static string AtomicWrite(string path, byte[] content)
    {
        var directory = Path.GetDirectoryName(path)
                        ?? throw new InvalidOperationException("Report path has no directory.");
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       64 * 1024, FileOptions.WriteThrough))
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }

            // Existing unregistered output may be incomplete or belong to the user. Preserve it.
            // Publish only a newly completed file, then let the caller register the exact path.
            var candidate = path;
            for (var suffix = 2; ; suffix++)
            {
                try { File.Move(temporary, candidate); return candidate; }
                catch (IOException) when (File.Exists(candidate))
                {
                    candidate = Path.Combine(directory,
                        Path.GetFileNameWithoutExtension(path) + "-" + suffix + Path.GetExtension(path));
                }
            }
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
