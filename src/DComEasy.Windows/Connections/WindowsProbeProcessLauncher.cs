using static DComEasy.Core.Common.BackendText;
using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using DComEasy.Core.Common;
using DComEasy.Core.Connections;
using DComEasy.Core.Environment;
using DComEasy.Core.Users;
using DComEasy.Windows.Interop;

namespace DComEasy.Windows.Connections;

public sealed class WindowsProbeProcessLauncher : IConnectionProbeLauncher
{
    private readonly IAuditLogger _logger;

    public WindowsProbeProcessLauncher(IAuditLogger logger)
    {
        _logger = logger;
    }

    public async Task<OperationResult<ConnectionProbeResult>> RunAsync(
        LocalCredential credential,
        SidValue expectedSid,
        ConnectionProbeRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credential);
        ArgumentNullException.ThrowIfNull(request);
        if (!OperatingSystem.IsWindows())
        {
            return Failure("probe.platform", "unsupported", B("Probe.Platform"));
        }

        var executable = global::System.Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable))
        {
            return Failure("probe.launch", "path", B("Probe.Path"));
        }

        var pipeName = $"DComEasy-{Guid.NewGuid():N}";
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var pipe = ProbePipeProtocol.CreateServer(pipeName, expectedSid);
        SafeProcessHandle? process = null;
        IReadOnlyList<NetworkCheckResult> networkChecks = [];
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var limit = TimeoutFor(request);
        timeout.CancelAfter(limit);

        try
        {
            process = Launch(
                executable,
                credential,
                ProbeCommandLine.Build(pipeName, nonce, expectedSid.Value));
            await pipe.WaitForConnectionAsync(timeout.Token).ConfigureAwait(false);
            var handshake = await ProbePipeProtocol.ReadAsync<ProbeHandshake>(
                pipe,
                timeout.Token).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(handshake.Nonce),
                    Encoding.UTF8.GetBytes(nonce))
                || !string.Equals(handshake.Sid, expectedSid.Value, StringComparison.Ordinal))
            {
                return Failure(
                    "probe.identity",
                    "mismatch",
                    B("Probe.IdentityMismatch"));
            }

            await ProbePipeProtocol.WriteAsync(pipe, request, timeout.Token, ProbePipeProtocol.MaximumNodeMessageBytes)
                .ConfigureAwait(false);
            networkChecks = await ProbePipeProtocol.ReadAsync<NetworkCheckResult[]>(
                pipe, timeout.Token).ConfigureAwait(false);
            var result = await ProbePipeProtocol.ReadAsync<ConnectionProbeResult>(
                pipe,
                timeout.Token, ProbePipeProtocol.MaximumNodeMessageBytes).ConfigureAwait(false);
            await _logger.WriteAsync(
                request.InspectRpcPort ? "network.opc" : "probe.completed",
                new Dictionary<string, object?>
                {
                    ["host"] = request.Host,
                    ["progId"] = request.ProgId,
                    ["success"] = result.Success,
                    ["stage"] = result.Stage.ToString(),
                    ["code"] = result.Code,
                    ["clsid"] = request.Clsid,
                    ["resolvedClsid"] = result.ResolvedClsid,
                    ["nodeOperation"] = request.NodeOperation.ToString(),
                    ["rpcConnection"] = result.RpcConnection,
                    ["executionContext"] = result.ExecutionContext,
                    ["failureDetail"] = result.FailureDetail,
                    ["cleanupCode"] = result.CleanupCode,
                    ["verifiedInterfaces"] = result.VerifiedInterfaces
                },
                cancellationToken).ConfigureAwait(false);
            return OperationResult<ConnectionProbeResult>.Success(result);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            if (request.InspectRpcPort && process is not null)
            {
                // A pending COM call cannot send a result. Capture its socket before ending the child.
                RpcConnection? pending = null;
                try
                {
                    using var dns = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                    var peers = await Dns.GetHostAddressesAsync(request.Host, dns.Token).ConfigureAwait(false);
                    pending = ProbeTcpConnection.Find(GetProcessId(process), peers);
                }
                catch (Exception ex) when (ex is SocketException or OperationCanceledException) { }
                return OperationResult<ConnectionProbeResult>.Success(
                    ProbeErrorClassifier.ObservedFailure(ProbeStage.Timeout, "timeout", B("Network.PortTimeout"),
                        limit, null) with { RpcConnection = pending, NetworkChecks = networkChecks });
            }
            return OperationResult<ConnectionProbeResult>.Success(
                CreateTimeoutResult(limit, networkChecks));
        }
        catch (Exception exception) when (exception is
            Win32Exception
            or IOException
            or InvalidDataException
            or InvalidOperationException)
        {
            var code = exception is Win32Exception win32
                ? win32.NativeErrorCode.ToString()
                : exception.HResult.ToString("X8");
            return Failure(
                "probe.transport",
                code,
                B("Probe.TransportFailed", FromException(exception)));
        }
        finally
        {
            if (process is not null)
            {
                try { await ProbeProcessLifetime.FinishAsync(process, cancellationToken: timeout.Token).ConfigureAwait(false); }
                catch (Win32Exception exception)
                {
                    await _logger.TryWriteAsync("probe.processCleanupFailed", new Dictionary<string, object?>
                    {
                        ["code"] = exception.NativeErrorCode,
                        ["message"] = exception.Message
                    }, CancellationToken.None).ConfigureAwait(false);
                }
                finally { process.Dispose(); }
            }
        }
    }

    [DllImport("kernel32.dll")]
    private static extern int GetProcessId(SafeProcessHandle process);

    internal static TimeSpan TimeoutFor(ConnectionProbeRequest request) => request switch
    {
        { InspectRpcPort: true } => TimeSpan.FromSeconds(8),
        { NodeOperation: OpcNodeOperation.None } => ConnectionProbeRequest.TestTimeout,
        _ => TimeSpan.FromSeconds(60)
    };

    internal static ConnectionProbeResult CreateTimeoutResult(TimeSpan limit, IReadOnlyList<NetworkCheckResult>? networkChecks = null) =>
        ProbeErrorClassifier.ObservedFailure(
            ProbeStage.Timeout,
            "timeout",
            B("Probe.Timeout"),
            limit,
            B("Probe.TimeoutCheck")) with { NetworkChecks = networkChecks ?? [] };

    internal static SafeProcessHandle Launch(
        string executable,
        LocalCredential credential,
        IReadOnlyList<string> arguments)
    {
        var commandLine = new StringBuilder(Quote(executable));
        foreach (var argument in arguments)
        {
            commandLine.Append(' ').Append(Quote(argument));
        }

        var startup = new Advapi32Native.StartupInfo
        {
            Size = Marshal.SizeOf<Advapi32Native.StartupInfo>(),
            // The probe reuses our GUI executable; suppress Windows' startup cursor for background polls.
            Flags = Advapi32Native.StartfForceOffFeedback
        };
        var password = Marshal.StringToCoTaskMemUni(credential.Password);
        try
        {
            var created = Advapi32Native.CreateProcessWithLogon(
                credential.UserName,
                ".",
                password,
                Advapi32Native.LogonWithProfile,
                executable,
                commandLine,
                Advapi32Native.CreateNoWindow | Advapi32Native.CreateUnicodeEnvironment,
                IntPtr.Zero,
                Path.GetDirectoryName(executable),
                ref startup,
                out var processInformation);
            if (!created)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            try
            {
                // Retain the handle returned by CreateProcessWithLogonW. Reopening
                // by PID can be denied for a child running as another local account.
                return new SafeProcessHandle(processInformation.Process, ownsHandle: true);
            }
            finally
            {
                _ = Kernel32Native.CloseHandle(processInformation.Thread);

            }
        }
        finally
        {
            Marshal.ZeroFreeCoTaskMemUnicode(password);
        }
    }

    private static string Quote(string value) =>
        '"' + value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal) + '"';

    private static OperationResult<ConnectionProbeResult> Failure(
        string stage,
        string code,
        object message) => OperationResult<ConnectionProbeResult>.Failure(
            new OperationError(
                stage,
                code,
                message,
                ErrorConfidence.Confirmed));
}
