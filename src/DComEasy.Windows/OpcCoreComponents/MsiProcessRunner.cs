using static DComEasy.Core.Common.BackendText;
using System.Diagnostics;
using DComEasy.Core.OpcCoreComponents;
using DComEasy.Windows.Storage;

namespace DComEasy.Windows.OpcCoreComponents;

internal interface IMsiProcessRunner
{
    Task<MsiExecutionOutcome> RunAsync(
        OpcCoreComponentsAction action,
        string? payloadPath,
        string? productCode,
        CancellationToken cancellationToken);
}

internal sealed class MsiProcessRunner(string? logDirectory = null) : IMsiProcessRunner
{
    internal static string DefaultLogDirectory => DComEasyDataPaths.LogsDirectory;
    private readonly string _logDirectory = logDirectory ?? DefaultLogDirectory;

    public async Task<MsiExecutionOutcome> RunAsync(
        OpcCoreComponentsAction action,
        string? payloadPath,
        string? productCode,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Directory.CreateDirectory(_logDirectory);
        var logPath = Path.Combine(
            _logDirectory,
            $"opc-core-components-{DateTime.Now:yyyyMMdd-HHmmss}.msi.log");
        var startInfo = CreateStartInfo(action, payloadPath, productCode, logPath);

        using var process = Process.Start(startInfo)
                            ?? throw TextException<InvalidOperationException>(B("Msi.Start"));
        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        var outcome = MsiExitCodeMapper.Map(process.ExitCode, logPath);
        cancellationToken.ThrowIfCancellationRequested();
        return outcome;
    }

    internal static ProcessStartInfo CreateStartInfo(
        OpcCoreComponentsAction action,
        string? payloadPath,
        string? productCode,
        string logPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logPath);
        var startInfo = new ProcessStartInfo
        {
            FileName = Path.Combine(global::System.Environment.SystemDirectory, "msiexec.exe"),
            UseShellExecute = false,
            CreateNoWindow = true
        };

        if (action == OpcCoreComponentsAction.Repair)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(productCode);
            startInfo.ArgumentList.Add("/fa");
            startInfo.ArgumentList.Add(productCode);
        }
        else
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(payloadPath);
            startInfo.ArgumentList.Add("/i");
            startInfo.ArgumentList.Add(payloadPath);
            startInfo.ArgumentList.Add("ADDLOCAL=Complete");
            startInfo.ArgumentList.Add("REMOVE=DevEnvironment,TestServer");
        }

        startInfo.ArgumentList.Add("/qn");
        startInfo.ArgumentList.Add("/norestart");
        startInfo.ArgumentList.Add("/L*v");
        startInfo.ArgumentList.Add(logPath);
        return startInfo;
    }
}
