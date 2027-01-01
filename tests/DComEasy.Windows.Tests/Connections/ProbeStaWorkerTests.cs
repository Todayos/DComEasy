using System.Runtime.InteropServices;
using DComEasy.Core.Connections;
using DComEasy.Windows.Connections;

namespace DComEasy.Windows.Tests.Connections;

public sealed class ProbeStaWorkerTests
{
    [WindowsFact]
    public async Task Both_success_and_failure_wait_for_cleanup_and_STA_exit()
    {
        foreach (var success in new[] { true, false })
        {
            using var entered = new ManualResetEventSlim();
            using var release = new ManualResetEventSlim();
            Thread? worker = null;
            var result = success ? ProbeErrorClassifier.Succeeded(TimeSpan.Zero)
                : ProbeErrorClassifier.Classify(ProbeStage.DcomActivation, unchecked((int)0x80070005), TimeSpan.Zero);
            var task = ProbeStaWorker.RunAsync(() => { worker = Thread.CurrentThread; return result; },
                () => { entered.Set(); release.Wait(TimeSpan.FromSeconds(10)); }, Classify);
            try
            {
                Assert.True(entered.Wait(TimeSpan.FromSeconds(5)));
                Assert.False(task.IsCompleted);
                Assert.Equal(ApartmentState.STA, worker!.GetApartmentState());
            }
            finally { release.Set(); }
            Assert.Same(result, await task.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.False(worker!.IsAlive);
        }
    }

    [WindowsFact]
    public async Task Cleanup_errors_preserve_activation_failure_but_cannot_report_success()
    {
        foreach (var success in new[] { true, false })
        {
            var original = success ? ProbeErrorClassifier.Succeeded(TimeSpan.Zero)
                : ProbeErrorClassifier.Classify(ProbeStage.DcomActivation, unchecked((int)0x80070005), TimeSpan.Zero);
            var result = await ProbeStaWorker.RunAsync(() => original,
                () => throw new COMException("cleanup", unchecked((int)0x80004005)), Classify);
            Assert.False(result.Success);
            Assert.Equal(success ? ProbeStage.Cleanup : ProbeStage.DcomActivation, result.Stage);
            Assert.Equal(success ? "0x80004005" : "0x80070005", result.Code);
            if (!success) Assert.Equal("0x80004005", result.CleanupCode);
        }
    }

    private static ConnectionProbeResult Classify(Exception exception) =>
        ProbeErrorClassifier.Classify(ProbeStage.Cleanup, exception.HResult, TimeSpan.Zero);
}
