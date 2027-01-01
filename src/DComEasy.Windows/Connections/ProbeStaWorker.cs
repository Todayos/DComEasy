using DComEasy.Core.Connections;

namespace DComEasy.Windows.Connections;

internal static class ProbeStaWorker
{
    // A child must not publish its result (and exit) until COM cleanup and the
    // STA thread's own teardown have finished. The parent enforces the timeout.
    internal static Task<ConnectionProbeResult> RunAsync(Func<ConnectionProbeResult> execute,
        Action cleanup, Func<Exception, ConnectionProbeResult> classifyFailure) => Task.Run(() =>
    {
        ConnectionProbeResult? result = null;
        var thread = new Thread(() =>
        {
            try { result = execute(); }
            catch (Exception exception) { result = classifyFailure(exception); }
            finally
            {
                try { cleanup(); }
                catch (Exception exception)
                {
                    var failure = classifyFailure(exception);
                    result = result is { Success: false }
                        ? result with { CleanupCode = failure.Code } : failure;
                }
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result!;
    });
}
