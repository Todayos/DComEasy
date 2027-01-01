using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;
using DComEasy.Core.Common;
using DComEasy.Core.Connections;
using DComEasy.Core.Environment;
using DComEasy.Core.Users;
using Microsoft.Win32.SafeHandles;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Windows.Connections;

public sealed class WindowsOpcServerDiscoveryLauncher : IOpcServerDiscoveryLauncher
{
    private readonly IAuditLogger _logger;
    private readonly string? _executablePath;

    public WindowsOpcServerDiscoveryLauncher(IAuditLogger logger, string? executablePath = null)
    {
        _logger = logger;
        _executablePath = executablePath;
    }

    public async Task<OperationResult<OpcServerDiscoveryResult>> RunAsync(
        LocalCredential credential,
        SidValue expectedSid,
        OpcServerDiscoveryRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credential);
        ArgumentNullException.ThrowIfNull(request);
        if (!OperatingSystem.IsWindows())
            return Failure("discovery.platform", "unsupported", B("Probe.Platform"));

        var executable = _executablePath ?? global::System.Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable))
            return Failure("discovery.launch", "path", B("Probe.Path"));

        var pipeName = $"DComEasy-discovery-{Guid.NewGuid():N}";
        var nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await using var pipe = ProbePipeProtocol.CreateServer(pipeName, expectedSid);
        SafeProcessHandle? process = null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        try
        {
            process = WindowsProbeProcessLauncher.Launch(executable, credential,
                ProbeCommandLine.Build(pipeName, nonce, expectedSid.Value, ProbeOperationKind.Discovery));
            await pipe.WaitForConnectionAsync(timeout.Token).ConfigureAwait(false);
            var handshake = await ProbePipeProtocol.ReadAsync<ProbeHandshake>(pipe, timeout.Token).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(handshake.Nonce), Encoding.UTF8.GetBytes(nonce))
                || !string.Equals(handshake.Sid, expectedSid.Value, StringComparison.Ordinal))
                return Failure("discovery.identity", "mismatch", B("Probe.IdentityMismatch"));

            await ProbePipeProtocol.WriteAsync(pipe, request, timeout.Token).ConfigureAwait(false);
            var response = await ProbePipeProtocol.ReadAsync<OpcServerDiscoveryChildResponse>(
                pipe, timeout.Token, ProbePipeProtocol.MaximumNodeMessageBytes).ConfigureAwait(false);
            if (response.Result is null)
            {
                var failure = response.Failure;
                return Failure("discovery.opcenum", failure?.Code ?? "failed",
                    (object?)failure?.MessageText ?? (object?)failure?.Message ?? B("Probe.ServerDiscoveryFailed"),
                    (object?)failure?.SuggestionText ?? (object?)failure?.Suggestion);
            }

            var result = response.Result;
            await _logger.WriteAsync("opc.discovery.completed", new Dictionary<string, object?>
            {
                ["host"] = request.Host,
                ["port"] = request.Port,
                ["serverCount"] = result.Servers.Count,
                ["elapsedMilliseconds"] = result.Elapsed.TotalMilliseconds,
                ["truncated"] = result.Truncated,
                ["servers"] = result.Servers.Select(server => new
                {
                    server.DisplayName,
                    server.ProgId,
                    Clsid = server.Clsid.ToString("B"),
                    Categories = server.Categories.Select(CategoryText).ToArray()
                }).ToArray(),
                ["issues"] = result.Issues
            }, cancellationToken).ConfigureAwait(false);
            return OperationResult<OpcServerDiscoveryResult>.Success(result);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Failure("discovery.timeout", "timeout", B("Discovery.Timeout"),
                B("Discovery.TimeoutCheck"));
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or InvalidDataException or InvalidOperationException)
        {
            var code = exception is Win32Exception win32 ? win32.NativeErrorCode.ToString() : $"0x{exception.HResult:X8}";
            return Failure("discovery.transport", code, B("Probe.TransportFailed", FromException(exception)));
        }
        finally
        {
            if (process is not null)
            {
                try { await ProbeProcessLifetime.FinishAsync(process).ConfigureAwait(false); }
                catch (Win32Exception exception)
                {
                    await _logger.TryWriteAsync("opc.discovery.processCleanupFailed", new Dictionary<string, object?>
                    {
                        ["code"] = exception.NativeErrorCode,
                        ["message"] = exception.Message
                    }, CancellationToken.None).ConfigureAwait(false);
                }
                finally { process.Dispose(); }
            }
        }
    }

    private static string CategoryText(OpcServerRegistrationCategory category) => category switch
    {
        OpcServerRegistrationCategory.Da10 => "DA 1.0",
        OpcServerRegistrationCategory.Da20 => "DA 2.0",
        OpcServerRegistrationCategory.Da30 => "DA 3.0",
        _ => category.ToString()
    };

    private static OperationResult<OpcServerDiscoveryResult> Failure(
        string stage, string code, object message, object? suggestion = null) =>
        OperationResult<OpcServerDiscoveryResult>.Failure(
            new OperationError(stage, code, message, ErrorConfidence.Confirmed, suggestion));
}
