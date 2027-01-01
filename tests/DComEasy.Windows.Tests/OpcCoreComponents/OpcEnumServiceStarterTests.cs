using System.ComponentModel;
using System.ServiceProcess;
using DComEasy.Windows.OpcCoreComponents;

namespace DComEasy.Windows.Tests.OpcCoreComponents;

public sealed class OpcEnumServiceStarterTests
{
    [Fact]
    public async Task Already_running_service_is_not_started_again()
    {
        var handle = new Handle { Status = ServiceControllerStatus.Running };
        var result = await new OpcEnumServiceStarter(() => handle).EnsureRunningAsync(default);
        Assert.True(result.IsSuccess);
        Assert.False(result.Value);
        Assert.Equal(0, handle.StartCalls);
        Assert.True(handle.Disposed);
    }

    [Fact]
    public async Task Stopped_service_waits_for_confirmed_running_state()
    {
        var handle = new Handle();
        var result = await new OpcEnumServiceStarter(() => handle).EnsureRunningAsync(default);
        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
        Assert.Equal(1, handle.StartCalls);
        Assert.Equal(ServiceControllerStatus.Running, handle.Status);
    }

    [Fact]
    public async Task Pending_service_times_out_without_repeated_start_requests()
    {
        var handle = new Handle { Status = ServiceControllerStatus.StartPending };
        var result = await new OpcEnumServiceStarter(() => handle, TimeSpan.Zero).EnsureRunningAsync(default);
        Assert.False(result.IsSuccess);
        Assert.Equal("start-timeout", result.Error!.Code);
        Assert.Equal(0, handle.StartCalls);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(1058)]
    [InlineData(1060)]
    public async Task Native_service_failure_preserves_windows_error_code(int code)
    {
        var handle = new Handle { Error = new InvalidOperationException("Could not start", new Win32Exception(code)) };
        var result = await new OpcEnumServiceStarter(() => handle).EnsureRunningAsync(default);
        Assert.False(result.IsSuccess);
        Assert.Equal(code.ToString(), result.Error!.Code);
        Assert.Equal("opcenum.start", result.Error.Stage);
    }

    [Fact]
    public async Task Cancellation_never_opens_or_starts_service()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var calls = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new OpcEnumServiceStarter(() => { calls++; return new Handle(); }).EnsureRunningAsync(cancellation.Token));
        Assert.Equal(0, calls);
    }

    private sealed class Handle : IOpcEnumServiceHandle
    {
        public ServiceControllerStatus Status { get; set; } = ServiceControllerStatus.Stopped;
        public int StartCalls;
        public bool Disposed;
        public Exception? Error;
        public void Refresh() { }
        public void Start()
        {
            StartCalls++;
            if (Error is not null) throw Error;
            Status = ServiceControllerStatus.Running;
        }
        public void Continue() => Start();
        public void Dispose() => Disposed = true;
    }
}
