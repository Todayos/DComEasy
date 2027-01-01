using System.Runtime.InteropServices;
using DComEasy.Core.Environment;

namespace DComEasy.Core.Tests.Environment;

public sealed class EnvironmentReadinessTests
{
    [Theory]
    [InlineData("RpcSs")]
    [InlineData("DcomLaunch")]
    [InlineData("RpcEptMapper")]
    public void Stopped_required_service_is_not_ready(string stoppedService)
    {
        var snapshot = CreateSnapshot(
            isAdministrator: true,
            stoppedService: stoppedService);

        Assert.False(snapshot.IsLocallyReady);
    }

    [Fact]
    public void Non_administrator_is_not_ready()
    {
        var snapshot = CreateSnapshot(isAdministrator: false);

        Assert.False(snapshot.IsLocallyReady);
    }

    [Fact]
    public void Administrator_with_running_services_is_ready()
    {
        var snapshot = CreateSnapshot(isAdministrator: true);

        Assert.True(snapshot.IsLocallyReady);
    }

    private static EnvironmentSnapshot CreateSnapshot(
        bool isAdministrator,
        string? stoppedService = null)
    {
        var services = new[] { "RpcSs", "DcomLaunch", "RpcEptMapper" }
            .Select(name => new ServiceState(
                name,
                Exists: true,
                IsRunning: name != stoppedService))
            .ToArray();

        return new EnvironmentSnapshot(
            "Windows",
            Architecture.X64,
            isAdministrator,
            services);
    }
}
