using System.ComponentModel;
using System.Diagnostics;
using System.ServiceProcess;
using DComEasy.Core.Common;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Windows.OpcCoreComponents;

internal interface IOpcEnumServiceStarter
{
    Task<OperationResult<bool>> EnsureRunningAsync(CancellationToken cancellationToken);
}

internal interface IOpcEnumServiceHandle : IDisposable
{
    ServiceControllerStatus Status { get; }
    void Refresh();
    void Start();
    void Continue();
}

internal sealed class OpcEnumServiceStarter(
    Func<IOpcEnumServiceHandle>? factory = null,
    TimeSpan? timeout = null) : IOpcEnumServiceStarter
{
    public Task<OperationResult<bool>> EnsureRunningAsync(CancellationToken cancellationToken) => Task.Run(async () =>
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            using var service = (factory ?? (() => new WindowsServiceHandle()))();
            var elapsed = Stopwatch.StartNew();
            var requested = false;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                service.Refresh();
                var status = service.Status;
                if (status == ServiceControllerStatus.Running)
                    return OperationResult<bool>.Success(requested);
                if (!requested && status is ServiceControllerStatus.Stopped or ServiceControllerStatus.Paused)
                {
                    if (status == ServiceControllerStatus.Stopped) service.Start();
                    else service.Continue();
                    requested = true;
                }
                if (elapsed.Elapsed >= (timeout ?? TimeSpan.FromSeconds(30)))
                    return OperationResult<bool>.Failure(new("opcenum.start", "start-timeout",
                        B("Opc.StartTimeout", status), ErrorConfidence.Confirmed, B("Opc.StartHint")));
                await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var cause = exception;
            while (cause is not Win32Exception && cause.InnerException is not null) cause = cause.InnerException;
            var code = cause is Win32Exception native ? native.NativeErrorCode.ToString() : cause.HResult.ToString("X8");
            return OperationResult<bool>.Failure(new("opcenum.start", code,
                B("Opc.StartFailed", code, FromException(cause)), ErrorConfidence.Confirmed, B("Opc.StartHint")));
        }
    }, cancellationToken);

    private sealed class WindowsServiceHandle : IOpcEnumServiceHandle
    {
        private readonly ServiceController _service = new("OpcEnum");
        public ServiceControllerStatus Status => _service.Status;
        public void Refresh() => _service.Refresh();
        public void Start() => _service.Start();
        public void Continue() => _service.Continue();
        public void Dispose() => _service.Dispose();
    }
}
