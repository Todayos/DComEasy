using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using DComEasy.Core.Common;
using DComEasy.Core.Connections;

namespace DComEasy.Windows.Connections;

public static class ProbeChildRunner
{
    public static int Run(ProbeChildOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        try
        {
            return RunAsync(options, CancellationToken.None).GetAwaiter().GetResult();
        }
        catch
        {
            return 2;
        }
    }

    private static async Task<int> RunAsync(
        ProbeChildOptions options,
        CancellationToken cancellationToken)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var attemptId = Guid.NewGuid();
        using var identity = WindowsIdentity.GetCurrent();
        var actualSid = identity.User?.Value;
        if (actualSid is null
            || !string.Equals(actualSid, options.ExpectedSid.Value, StringComparison.Ordinal))
        {
            return 3;
        }

        await using var pipe = new NamedPipeClientStream(
            ".",
            options.PipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous);
        await pipe.ConnectAsync(10_000, cancellationToken).ConfigureAwait(false);
        await ProbePipeProtocol.WriteAsync(
            pipe,
            new ProbeHandshake(options.Nonce, actualSid),
            cancellationToken).ConfigureAwait(false);

        if (options.Operation == ProbeOperationKind.Discovery)
        {
            var request = await ProbePipeProtocol.ReadAsync<OpcServerDiscoveryRequest>(
                pipe, cancellationToken).ConfigureAwait(false);
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            var preflight = await new ConnectionNetworkPreflight().RunAsync(
                request.Host, cancellationToken, request.Port).ConfigureAwait(false);
            if (preflight.Failure is not null)
            {
                await ProbePipeProtocol.WriteAsync(pipe,
                    new OpcServerDiscoveryChildResponse(null, preflight.Failure), cancellationToken,
                    ProbePipeProtocol.MaximumNodeMessageBytes).ConfigureAwait(false);
                return 1;
            }

            try
            {
                var discovered = await RunDiscoveryOnStaAsync(request.Host, cancellationToken).ConfigureAwait(false);
                var result = new OpcServerDiscoveryResult(discovered.Servers, preflight.Checks,
                    discovered.Issues, stopwatch.Elapsed, discovered.Truncated);
                await ProbePipeProtocol.WriteAsync(pipe,
                    new OpcServerDiscoveryChildResponse(result, null), cancellationToken,
                    ProbePipeProtocol.MaximumNodeMessageBytes).ConfigureAwait(false);
                return 0;
            }
            catch (Exception exception) when (exception is COMException or InvalidCastException)
            {
                var failure = ProbeErrorClassifier.ObservedFailure(ProbeStage.ServerDiscovery,
                    $"0x{exception.HResult:X8}", BackendText.FromException(exception), stopwatch.Elapsed,
                    BackendText.B("Probe.EndpointCheck", request.Port));
                await ProbePipeProtocol.WriteAsync(pipe,
                    new OpcServerDiscoveryChildResponse(null, failure), cancellationToken,
                    ProbePipeProtocol.MaximumNodeMessageBytes).ConfigureAwait(false);
                return 1;
            }
        }
        else
        {
            var request = await ProbePipeProtocol.ReadAsync<ConnectionProbeRequest>(
                pipe,
                cancellationToken, ProbePipeProtocol.MaximumNodeMessageBytes).ConfigureAwait(false);
            var result = await new OpcAutomationProbe().RunAsync(request, cancellationToken,
                checks => ProbePipeProtocol.WriteAsync(pipe, checks.ToArray(), cancellationToken))
                .ConfigureAwait(false);
            result = result with { ExecutionContext = new ProbeExecutionContext(attemptId, startedAt, DateTimeOffset.UtcNow,
                global::System.Environment.MachineName, identity.Name, actualSid, global::System.Environment.ProcessId,
                (request.Clsid is null ? "OPCEnum ProgID resolution / Direct CLSID activation" : "Direct CLSID activation")
                    + (result.ResolvedClsid is { } clsid ? " / " + clsid.ToString("B") : "")) };
            await ProbePipeProtocol.WriteAsync(pipe, result, cancellationToken, ProbePipeProtocol.MaximumNodeMessageBytes)
                .ConfigureAwait(false);
            return result.Success ? 0 : 1;
        }
    }

    private static Task<(IReadOnlyList<OpcServerDescriptor> Servers,
        IReadOnlyList<OpcServerDiscoveryIssue> Issues, bool Truncated)> RunDiscoveryOnStaAsync(
        string host, CancellationToken cancellationToken) => Task.Run(() =>
    {
        (IReadOnlyList<OpcServerDescriptor>, IReadOnlyList<OpcServerDiscoveryIssue>, bool) result = default;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { result = OpcServerResolver.Discover(host, cancellationToken); }
            catch (Exception exception) { failure = exception; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        return result;
    }, cancellationToken);
}

internal sealed record OpcServerDiscoveryChildResponse(
    OpcServerDiscoveryResult? Result,
    ConnectionProbeResult? Failure);
