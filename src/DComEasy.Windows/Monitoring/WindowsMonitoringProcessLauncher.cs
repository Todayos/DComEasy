using System.ComponentModel;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using DComEasy.Core.Common;
using DComEasy.Core.Monitoring;
using DComEasy.Core.Users;
using DComEasy.Windows.Connections;
using Microsoft.Win32.SafeHandles;

namespace DComEasy.Windows.Monitoring;

public sealed class WindowsMonitoringProcessLauncher : IMonitoringSessionLauncher
{
    public async Task<IMonitoringSession> StartAsync(LocalCredential credential, SidValue expectedSid,
        MonitoringTaskDefinition definition, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var executable = global::System.Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable)) throw new InvalidOperationException("Application path is unavailable.");

        var pipeName = $"DComEasy-Monitor-{Guid.NewGuid():N}";
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var pipe = ProbePipeProtocol.CreateServer(pipeName, expectedSid);
        SafeProcessHandle? process = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            process = WindowsProbeProcessLauncher.Launch(executable, credential,
                ProbeCommandLine.Build(pipeName, nonce, expectedSid.Value, ProbeOperationKind.Monitoring));
            await pipe.WaitForConnectionAsync(timeout.Token).ConfigureAwait(false);
            var handshake = await ProbePipeProtocol.ReadAsync<ProbeHandshake>(pipe, timeout.Token).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(handshake.Nonce), Encoding.UTF8.GetBytes(nonce))
                || !string.Equals(handshake.Sid, expectedSid.Value, StringComparison.Ordinal))
                throw new InvalidDataException("Monitoring child identity handshake failed.");

            await MonitoringPipeProtocol.WriteAsync(pipe, new MonitoringInitialization(definition), timeout.Token)
                .ConfigureAwait(false);
            var ready = await MonitoringPipeProtocol.ReadAsync<MonitoringPipeResponse>(pipe, timeout.Token)
                .ConfigureAwait(false);
            if (!ready.Success) throw new InvalidOperationException(ready.Error ?? "Monitoring child failed to initialize.");
            return new WindowsMonitoringProcessSession(definition, pipe, process);
        }
        catch
        {
            pipe.Dispose();
            if (process is not null)
            {
                try { await ProbeProcessLifetime.FinishAsync(process).ConfigureAwait(false); }
                catch (Win32Exception) { }
                process.Dispose();
            }
            throw;
        }
    }

    private sealed class WindowsMonitoringProcessSession(
        MonitoringTaskDefinition definition,
        NamedPipeServerStream pipe,
        SafeProcessHandle process) : IMonitoringSession
    {
        private readonly SemaphoreSlim _gate = new(1, 1);
        private bool _disposed;
        private string? _fatalError;

        public async Task<MonitoringBatch> ReadAsync(long roundId, DateTimeOffset roundStartedAtUtc,
            CancellationToken cancellationToken)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_disposed) throw new ObjectDisposedException(nameof(WindowsMonitoringProcessSession));
                if (_fatalError is not null) return FailedBatch(roundId, roundStartedAtUtc, _fatalError);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(60));
                try
                {
                    await MonitoringPipeProtocol.WriteAsync(pipe,
                        new MonitoringPipeCommand(MonitoringCommandKind.Read, roundId, roundStartedAtUtc), timeout.Token)
                        .ConfigureAwait(false);
                    var response = await MonitoringPipeProtocol.ReadAsync<MonitoringPipeResponse>(pipe, timeout.Token)
                        .ConfigureAwait(false);
                    if (!response.Success || response.Batch is null)
                    {
                        _fatalError = response.Error ?? "Monitoring child returned an empty batch.";
                        return FailedBatch(roundId, roundStartedAtUtc, _fatalError);
                    }
                    return response.Batch;
                }
                catch (Exception exception) when (exception is IOException or InvalidDataException
                    or OperationCanceledException)
                {
                    if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested) throw;
                    _fatalError = exception.ToString();
                    return FailedBatch(roundId, roundStartedAtUtc, _fatalError);
                }
            }
            finally { _gate.Release(); }
        }

        public async ValueTask DisposeAsync()
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_disposed) return;
                _disposed = true;
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await MonitoringPipeProtocol.WriteAsync(pipe,
                        new MonitoringPipeCommand(MonitoringCommandKind.Stop, 0, default), timeout.Token).ConfigureAwait(false);
                    _ = await MonitoringPipeProtocol.ReadAsync<MonitoringPipeResponse>(pipe, timeout.Token).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is IOException or InvalidDataException or OperationCanceledException)
                {
                }
                pipe.Dispose();
                try { await ProbeProcessLifetime.FinishAsync(process).ConfigureAwait(false); }
                catch (Win32Exception) { }
                process.Dispose();
            }
            finally { _gate.Release(); _gate.Dispose(); }
        }

        private MonitoringBatch FailedBatch(long roundId, DateTimeOffset startedAt, string error)
        {
            var sampledAt = DateTimeOffset.UtcNow;
            return new MonitoringBatch(definition.TaskId, null, roundId, startedAt, sampledAt,
                definition.Points.Select(point => new MonitoringSample(roundId, startedAt, sampledAt,
                    point.ItemId, string.Empty, "Error", null, 0, null, error)).ToArray());
        }
    }
}
