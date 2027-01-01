using System.Text.Json;
using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

public sealed class MonitoringEventStore
{
    private const int SchemaVersion = 1;
    private readonly string _directory;
    private readonly object _indexSync = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public MonitoringEventStore(string? directory = null)
    {
        _directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DComEasy", "monitor-events");
    }

    public void SaveSnapshot(MonitoringEventSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.EventId == Guid.Empty) throw new ArgumentException("Event identity cannot be empty.", nameof(snapshot));
        lock (_indexSync)
        {
            Directory.CreateDirectory(_directory);
            AtomicJsonFile.Write(SnapshotPath(snapshot.EventId),
                new MonitoringEventSnapshotFile(SchemaVersion, snapshot), JsonOptions);
            if (!File.Exists(IndexPath(snapshot.EventId))) WriteIndex(PendingIndex(snapshot));
        }
    }

    public IReadOnlyList<MonitoringEventIndexEntry> ReadHistory(Action<Exception> onError)
    {
        ArgumentNullException.ThrowIfNull(onError);
        var entries = new List<MonitoringEventIndexEntry>();
        if (!Directory.Exists(_directory)) return entries;
        try
        {
            RecoverOrphanSnapshots(onError);
            foreach (var path in Directory.EnumerateFiles(_directory, "*.index.json"))
            {
                try
                {
                    MonitoringEventIndexFile? file;
                    lock (_indexSync)
                        file = JsonSerializer.Deserialize<MonitoringEventIndexFile>(AtomicJsonFile.ReadText(path), JsonOptions);
                    if (file is null || file.Index is null || file.SchemaVersion != SchemaVersion
                        || Path.GetFileName(path) != file.Index.EventId.ToString("N") + ".index.json")
                        throw new InvalidDataException($"Unsupported monitoring event index schema in '{path}'.");
                    entries.Add(file.Index);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
                { onError(exception); }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { onError(exception); }
        return entries.OrderByDescending(entry => entry.TriggeredAtUtc).ToArray();
    }

    public IReadOnlyList<StoredMonitoringEvent> ReadPending(Action<Exception> onError)
    {
        ArgumentNullException.ThrowIfNull(onError);
        var events = new List<StoredMonitoringEvent>();
        if (!Directory.Exists(_directory)) return events;
        try
        {
            foreach (var path in Directory.EnumerateFiles(_directory, "*.snapshot.json"))
            {
                try
                {
                    var file = JsonSerializer.Deserialize<MonitoringEventSnapshotFile>(AtomicJsonFile.ReadText(path), JsonOptions);
                    if (file is null || file.Snapshot is null || file.SchemaVersion != SchemaVersion)
                        throw new InvalidDataException($"Unsupported monitoring event schema in '{path}'.");
                    var index = ReadIndex(file.Snapshot.EventId)
                        ?? new MonitoringEventIndexEntry(file.Snapshot.EventId, file.Snapshot.TaskId,
                            MonitoringEventState.PendingReport);
                    if (index.State != MonitoringEventState.Completed)
                        events.Add(new StoredMonitoringEvent(file.Snapshot, index));
                }
                catch (Exception exception) when (exception is IOException
                    or UnauthorizedAccessException or JsonException or InvalidDataException)
                {
                    onError(exception);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            onError(exception);
        }
        return events.OrderBy(item => item.Snapshot.Trigger.TriggeredAtUtc).ToArray();
    }

    public StoredMonitoringEvent? TryRead(Guid eventId)
    {
        var snapshotPath = SnapshotPath(eventId);
        if (!File.Exists(snapshotPath)) return null;
        var file = JsonSerializer.Deserialize<MonitoringEventSnapshotFile>(AtomicJsonFile.ReadText(snapshotPath), JsonOptions);
        if (file is null || file.Snapshot is null || file.SchemaVersion != SchemaVersion || file.Snapshot.EventId != eventId
            || file.Snapshot.Trigger is null || file.Snapshot.Points is null || file.Snapshot.Batches is null)
            throw new InvalidDataException($"Unsupported monitoring event schema in '{snapshotPath}'.");
        var index = ReadIndex(eventId) ?? PendingIndex(file.Snapshot);
        return new StoredMonitoringEvent(file.Snapshot, index);
    }

    public void UpdateIndex(MonitoringEventIndexEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        WriteIndex(entry);
    }

    public void MarkCompleted(MonitoringEventIndexEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.State != MonitoringEventState.Completed)
            throw new ArgumentException("Completed event index must have Completed state.", nameof(entry));
        WriteIndex(entry);
    }

    public void MarkFailed(Guid eventId, string fullError)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullError);
        var current = ReadIndex(eventId) ?? throw new FileNotFoundException("Monitoring event index was not found.", IndexPath(eventId));
        WriteIndex(current with
        {
            State = MonitoringEventState.Failed,
            LastError = fullError,
            RetryCount = checked(current.RetryCount + 1)
        });
    }

    private void RecoverOrphanSnapshots(Action<Exception> onError)
    {
        foreach (var path in Directory.EnumerateFiles(_directory, "*.snapshot.json"))
        {
            try
            {
                if (!Guid.TryParseExact(Path.GetFileName(path)[..^".snapshot.json".Length], "N", out var eventId)
                    || eventId == Guid.Empty)
                    throw new InvalidDataException($"Invalid monitoring event snapshot identity in '{path}'.");
                lock (_indexSync)
                {
                    // Never replace an existing index: its failed/completed state must survive recovery.
                    if (File.Exists(IndexPath(eventId))) continue;
                    var stored = TryRead(eventId);
                    if (stored is not null) WriteIndex(PendingIndex(stored.Snapshot));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                or JsonException or InvalidDataException)
            { onError(exception); }
        }
    }

    private static MonitoringEventIndexEntry PendingIndex(MonitoringEventSnapshot snapshot) => new(
        snapshot.EventId, snapshot.TaskId, MonitoringEventState.PendingReport,
        TriggeredAtUtc: snapshot.Trigger.TriggeredAtUtc, TaskName: snapshot.TaskName,
        PreTriggerIncomplete: snapshot.PreTriggerIncomplete, PostTriggerIncomplete: snapshot.PostTriggerIncomplete);

    private MonitoringEventIndexEntry? ReadIndex(Guid eventId)
    {
        lock (_indexSync)
        {
            var path = IndexPath(eventId);
            if (!File.Exists(path)) return null;
            var file = JsonSerializer.Deserialize<MonitoringEventIndexFile>(AtomicJsonFile.ReadText(path), JsonOptions);
            if (file is null || file.Index is null || file.SchemaVersion != SchemaVersion || file.Index.EventId != eventId)
                throw new InvalidDataException($"Unsupported monitoring event index schema in '{path}'.");
            return file.Index;
        }
    }

    private void WriteIndex(MonitoringEventIndexEntry entry)
    {
        lock (_indexSync)
        {
            Directory.CreateDirectory(_directory);
            AtomicJsonFile.Write(IndexPath(entry.EventId),
                new MonitoringEventIndexFile(SchemaVersion, entry), JsonOptions);
        }
    }

    private string SnapshotPath(Guid eventId) => Path.Combine(_directory, eventId.ToString("N") + ".snapshot.json");
    private string IndexPath(Guid eventId) => Path.Combine(_directory, eventId.ToString("N") + ".index.json");
}
