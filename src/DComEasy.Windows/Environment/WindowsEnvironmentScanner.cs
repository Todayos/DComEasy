using static DComEasy.Core.Common.BackendText;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using DComEasy.Core.Common;
using DComEasy.Core.Environment;

namespace DComEasy.Windows.Environment;

public sealed class WindowsEnvironmentScanner : IEnvironmentScanner
{
    private static readonly string[] RequiredServices =
        ["RpcSs", "DcomLaunch", "RpcEptMapper"];

    public Task<OperationResult<EnvironmentSnapshot>> ScanAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows())
        {
            return Task.FromResult(OperationResult<EnvironmentSnapshot>.Failure(
                new OperationError(
                    "environment.os",
                    "unsupported",
                    B("Platform.Application"),
                    ErrorConfidence.Confirmed)));
        }

        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            var services = RequiredServices.Select(ReadService).ToArray();
            var snapshot = new EnvironmentSnapshot(
                RuntimeInformation.OSDescription,
                RuntimeInformation.OSArchitecture,
                principal.IsInRole(WindowsBuiltInRole.Administrator),
                services);
            return Task.FromResult(OperationResult<EnvironmentSnapshot>.Success(snapshot));
        }
        catch (Exception exception) when (
            exception is InvalidOperationException
            or System.ComponentModel.Win32Exception)
        {
            return Task.FromResult(OperationResult<EnvironmentSnapshot>.Failure(
                new OperationError(
                    "environment.scan",
                    exception.HResult.ToString("X8"),
                    B("Environment.ReadFailed", FromException(exception)),
                    ErrorConfidence.Confirmed)));
        }
    }

    private static ServiceState ReadService(string serviceName)
    {
        try
        {
            using var controller = new ServiceController(serviceName);
            return new ServiceState(
                serviceName,
                Exists: true,
                IsRunning: controller.Status == ServiceControllerStatus.Running);
        }
        catch (InvalidOperationException)
        {
            return new ServiceState(serviceName, Exists: false, IsRunning: false);
        }
    }
}
