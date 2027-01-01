using System.Diagnostics;
using System.Runtime.InteropServices;
using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Configuration;
using DComEasy.Core.Connections;
using DComEasy.Core.Localization;
using DComEasy.Core.Users;

internal static partial class Program
{
    private static void CheckOperationProgress(string? output, bool realTimeouts)
    {
        var directory = Directory.CreateTempSubdirectory("DComEasyProgress-").FullName;
        var language = Path.Combine(directory, "language");
        File.WriteAllText(language, "zh-CN");
        var probe = new DelayedProbe();
        var config = new DelayedConfiguration();
        using var connection = Open(new NeverWrite(), probe);
        using var setup = Open(config, new NeverProbe());
        var nav = Field<TabControl>(connection, "MainTabs");
        nav.SelectedIndex = 2;
        Field<TextBox>(connection, "HostTextBox").Text = "192.0.2.10";
        Field<Control>(connection, "ProgIdTextBox").Text = "Test.Server";
        var run = Field<Button>(connection, "TestConnectionButton");
        var started = Stopwatch.StartNew();
        run.PerformClick();
        PumpUntil(() => probe.Entered, "the delayed server must be reached");
        Check(!connection.UseWaitCursor && run.Enabled && run.Text == "取消测试",
            "the primary button must cancel the active test while the rest of the page stays responsive");
        Check(!connection.Controls.Find("ConnectionSummaryBanner", true).Single().Visible,
            "the idle connection banner must not cover live progress");
        var results = Field<TabControl>(connection, "_connectionResultsTabs");
        results.SelectedIndex = 1;
        Application.DoEvents();
        Check(results.SelectedIndex == 1 && results.Enabled, "history must be available during the test");
        results.SelectedIndex = 0;
        CheckNetworkAvailable(connection);
        nav.SelectedIndex = 2;
        Field<TabControl>(setup, "MainTabs").SelectedIndex = 1;
        var presenter = Field<MainFormPresenter>(setup, "_presenter");
        using var approval = new System.Windows.Forms.Timer { Interval = 40 };
        approval.Tick += (_, _) =>
        {
            foreach (var dialog in setup.OwnedForms.Where(dialog => dialog.Modal).ToArray())
            {
                var yes = Descendants(dialog).OfType<Button>().FirstOrDefault(b => b.DialogResult == DialogResult.Yes);
                if (yes is null) { Check(false, "unexpected configuration dialog"); dialog.Close(); }
                else yes.PerformClick();
            }
        };
        approval.Start();
        var applied = (Task)typeof(MainForm).GetMethod("RunAsync", PrivateInstance)!.Invoke(setup,
            [(Func<CancellationToken, Task>)presenter.ConfigureAsync, false])!;
        PumpUntil(() => config.Entered, "the simulated configuration must start");
        Check(!config.OnUiThread, "planning and applying must run away from the UI thread");
        Check(!setup.UseWaitCursor && Field<Button>(setup, "ConfigurationTemplateButton").Enabled
            && !Field<Button>(setup, "ConfigureButton").Enabled, "keep navigation enabled without simultaneous writes");
        CheckNetworkAvailable(setup);
        Field<TabControl>(setup, "MainTabs").SelectedIndex = 1;
        PumpUntil(() => started.ElapsedMilliseconds >= 2300, "wait for a live elapsed-time tick");
        foreach (var form in new[] { connection, setup })
        {
            var elapsed = Descendants(form).FirstOrDefault(c => c.Visible && c.Name == "OperationElapsed");
            Check(elapsed is not null && elapsed.Text.Contains("秒") && !elapsed.Text.Contains('/')
                && !elapsed.Text.Contains("30") && !elapsed.Text.Contains("60"),
                "progress must show elapsed time without a deadline");
            if (elapsed is not null)
            {
                var last = elapsed.Text;
                PumpUntil(() => elapsed.Text != last, "the elapsed-time label must keep updating");
            }
            SaveThemeScreenshot(form, output, form == connection ? "connection" : "configuration");
            if (!realTimeouts) Field<CancellationTokenSource>(form, "_operationCancellation").CancelAfter(100);
        }
        if (realTimeouts)
        {
            while (started.Elapsed.TotalSeconds < 68 && !applied.IsCompleted)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            Check(probe.CancelledAt is >= 28 and <= 32, $"connection deadline: {probe.CancelledAt:F1}s");
            Check(config.CancelledAt is >= 58 and <= 62, $"configuration deadline: {config.CancelledAt:F1}s");
            Console.WriteLine($"Cancellation after {probe.CancelledAt:F1}s / {config.CancelledAt:F1}s");
        }
        PumpUntil(() => probe.Token.IsCancellationRequested && config.Token.IsCancellationRequested, "cancel both workers");
        Application.DoEvents();
        Check(run.Enabled && run.Text == UiText.Get("App.MainForm_Designer.TestConnection")
            && Field<RichTextBox>(connection, "ConnectionLogTextBox").Text.Contains("超时"),
            "a stuck probe must not prevent retry or hide the timed-out stage");
        Check(Descendants(setup).Any(c => c.Visible && c.Text.Contains("启动和激活权限限制") && c.Text.Contains("超时")),
            "show timeout in the configuration page, even while a write is finishing");
        Check(!Field<Button>(setup, "ConfigureButton").Enabled,
            "do not allow a second configuration while the previous write is still finishing");
        SaveThemeScreenshot(connection, output, "connection-timeout");
        var action = Field<LinkLabel>(connection, "_connectionActionLink");
        var error = Field<RichTextBox>(connection, "ConnectionLogTextBox");
        var details = Field<RichTextBox>(connection, "_connectionHistoryDetails");
        Check(error.Text.Contains("192.0.2.10") && error.Text.Contains("Test.Server") && error.Text.Contains("test-user")
            && !error.Text.Contains("simulated") && !error.Text.Contains("代码：timeout") && !error.Text.Contains("阶段：Timeout"),
            "a timeout must show real inputs and the observed last step, never a password or a synthetic error code");
        Check(!action.Visible, "the timeout report must not contain a redundant network shortcut");
        CheckCurrentRecord(connection);
        results.SelectedIndex = 1;
        Check(details.Visible && details.Text == error.Text, "timeout details must match the saved attempt");
        SaveThemeScreenshot(connection, output, "connection-timeout-history");
        results.SelectedIndex = 0;
        Check(nav.SelectedIndex == 2 && error.Visible && probe.Calls == 1, "keep the timed-out attempt in place");
        SaveThemeScreenshot(setup, output, "configuration-timeout");
        probe.Result.TrySetResult(OperationResult<ConnectionProbeResult>.Success(
            ProbeErrorClassifier.Succeeded(TimeSpan.FromSeconds(1))));
        config.Finish.TrySetResult(new ConfigurationRunResult(Guid.NewGuid(), true, []));
        PumpUntil(() => applied.IsCompleted && run.Enabled && Field<Button>(setup, "ConfigureButton").Enabled,
            "operations must release their busy state after cleanup");
        applied.GetAwaiter().GetResult();
        Application.DoEvents();
        Check(Field<RichTextBox>(connection, "ConnectionLogTextBox").Text.Contains("超时")
            && probe.Calls == 1, "late success cannot start browsing or replace a timeout");
        Check(Descendants(setup).Any(c => c.Visible && c.Text.Contains("超时")), "late results must not replace the timeout");

        var held = new DelayedProbe();
        var network = new FakeNetworkTools { Hold = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        using var manual = Open(new NeverWrite(), held, network);
        var pages = Field<TabControl>(manual, "MainTabs");
        pages.SelectedIndex = 2;
        Field<TextBox>(manual, "HostTextBox").Text = "192.0.2.11";
        Field<Control>(manual, "ProgIdTextBox").Text = "Test.Manual";
        var button = Field<Button>(manual, "TestConnectionButton");
        var history = Field<DataGridView>(manual, "_connectionHistoryGrid");
        var baseline = history.Rows.Count;
        var original = button.Text;
        button.PerformClick();
        PumpUntil(() => held.Entered, "the cancellable probe must start");
        Check(button.Enabled && button.Text == "取消测试" && Field<TextBox>(manual, "HostTextBox").ReadOnly,
            "a running probe must keep cancel enabled and protect its inputs");
        SaveThemeScreenshot(manual, output, "connection-cancel-button");
        pages.SelectedIndex = 3;
        var checkNetwork = Field<Button>(manual, "NetworkCheckButton");
        var networkHost = Field<TextBox>(manual, "NetworkHostTextBox");
        checkNetwork.PerformClick();
        PumpUntil(() => network.Checks == 1, "start a parallel network check");
        checkNetwork.PerformClick();
        PumpUntil(() => !networkHost.ReadOnly, "cancel only the network check");
        Check(network.CheckToken.IsCancellationRequested && !held.Token.IsCancellationRequested && Field<bool>(manual, "_isBusy"),
            "cancelling a network check must leave the connection test running");
        checkNetwork.PerformClick();
        PumpUntil(() => network.Checks == 2, "restart the independent check");
        pages.SelectedIndex = 2;
        WithoutModal(manual, button.PerformClick);
        PumpUntil(() => !Field<bool>(manual, "_isBusy"), "cancelling must release the UI without waiting for a hung probe");
        Check(held.Token.IsCancellationRequested && held.Calls == 1 && button.Enabled && button.Text == original,
            "cancel the existing probe exactly once and restore the test button");
        Check(!network.CheckToken.IsCancellationRequested && networkHost.ReadOnly,
            "cancelling the connection must leave the parallel network check running");
        network.Hold.SetResult();
        PumpUntil(() => !networkHost.ReadOnly, "the other check must complete normally");
        var cancelled = Field<RichTextBox>(manual, "ConnectionLogTextBox");
        Check(cancelled.Text.Contains("已取消") && cancelled.Text.Contains("连接 OPC 服务器")
            && cancelled.Text.Contains("192.0.2.11") && !cancelled.Text.Contains("超时")
            && !Field<LinkLabel>(manual, "_connectionActionLink").Visible
            && !Field<TextBox>(manual, "HostTextBox").ReadOnly
            && manual.Controls.Find("ConnectionSummaryBanner", true).Single().Text == "已取消",
            "manual cancellation is neither a failure nor a timeout");
        Check(history.RowCount == baseline + 1 && history["Result", 0].Value?.ToString() == "已取消",
            "record one cancelled attempt");
        CheckCurrentRecord(manual);
        SaveThemeScreenshot(manual, output, "connection-cancelled");
        var late = held.Result;
        held.Entered = false;
        held.DelayBrowse = true;
        held.Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        SelectLanguage(Field<Control>(manual, "LanguageSelectorControl"), "en-US");
        Check(cancelled.Text.Contains("cancelled", StringComparison.OrdinalIgnoreCase)
            && history["Result", 0].Value?.ToString() == "Cancelled", "localize cancelled history and details");
        button.PerformClick();
        PumpUntil(() => held.Entered, "a retry must be able to reach node browsing");
        Check(button.Enabled && button.Text == "Cancel test", "the retry also supports cancellation");
        late.TrySetResult(OperationResult<ConnectionProbeResult>.Success(ProbeErrorClassifier.Succeeded(TimeSpan.Zero)));
        Application.DoEvents();
        button.PerformClick();
        PumpUntil(() => !Field<bool>(manual, "_isBusy"), "browsing must also be cancellable");
        held.Result.TrySetResult(OperationResult<ConnectionProbeResult>.Success(ProbeErrorClassifier.Succeeded(TimeSpan.Zero)));
        Application.DoEvents();
        Check(history.RowCount == baseline + 2 && history["Result", 0].Value?.ToString() == "Cancelled"
            && cancelled.Text.Contains(UiText.Get("App.Progress.Browse"))
            && held.Token.IsCancellationRequested && held.Calls == 3 && !Field<Button>(manual, "OpcRefreshButton").Enabled,
            "late results must not revive a cancelled session or add new history entries");
        CheckCurrentRecord(manual);
        SaveThemeScreenshot(manual, output, "connection-cancelled-en");
        SelectLanguage(Field<Control>(manual, "LanguageSelectorControl"), "zh-CN");

        MainForm Open(IConfigurationCoordinator coordinator, IConnectionProbeLauncher launcher, FakeNetworkTools? tools = null)
        {
            var form = new MainForm(coordinator, launcher, new Inspector(), networkTools: tools ?? new FakeNetworkTools(),
                languagePreferencePath: language, connectionHistoryDirectory: directory)
            { Size = new Size(1180, 760), ShowInTaskbar = false };
            form.Show();
            form.ShowInspection(Snapshot());
            form.SetCredentials(new("test-user", "simulated"));
            PumpUntil(() => Field<MainFormPresenter>(form, "_presenter").UserVerified
                && !Field<bool>(form, "_isBusy"), "test identity must be ready");
            return form;
        }

        static void CheckNetworkAvailable(MainForm form)
        {
            Field<Button>(form, "NetworkNavigationButton").PerformClick();
            var check = Field<Button>(form, "NetworkCheckButton");
            Check(check.Visible && check.Enabled, "read-only network check must be available");
            if (!check.Enabled) return;
            check.PerformClick();
            PumpUntil(() => Field<DataGridView>(form, "NetworkGrid").Rows.Count > 0, "network check must return results");
            Check(Field<bool>(form, "_isBusy"), "completing a network check must not end the main action");
        }
    }

    private sealed class DelayedProbe : IConnectionProbeLauncher
    {
        internal TaskCompletionSource<OperationResult<ConnectionProbeResult>> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool DelayBrowse;
        internal CancellationToken Token;
        internal volatile bool Entered;
        internal double CancelledAt;
        internal int Calls;
        public Task<OperationResult<ConnectionProbeResult>> RunAsync(LocalCredential c, SidValue sid, ConnectionProbeRequest request, CancellationToken token)
        {
            Calls++;
            if (DelayBrowse && request.NodeOperation == OpcNodeOperation.None)
                return Task.FromResult(OperationResult<ConnectionProbeResult>.Success(ProbeErrorClassifier.Succeeded(TimeSpan.Zero)));
            Token = token;
            var clock = Stopwatch.StartNew();
            token.Register(() => CancelledAt = clock.Elapsed.TotalSeconds);
            Entered = true;
            return Result.Task;
        }
    }

    private sealed class DelayedConfiguration : IConfigurationCoordinator
    {
        private readonly int _uiThread = Environment.CurrentManagedThreadId;
        internal readonly TaskCompletionSource<ConfigurationRunResult> Finish = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal volatile bool Entered;
        internal bool OnUiThread;
        internal CancellationToken Token;
        internal double CancelledAt;
        public Task<OperationResult<LocalUserCheck>> EnsureUserAsync(LocalCredential c, bool create, CancellationToken t) =>
            new NeverWrite().EnsureUserAsync(c, create, t);
        public Task<OperationResult<ConfigurationPlan>> PlanAsync(ConfigurationRequest request, CancellationToken token)
        {
            OnUiThread |= Environment.CurrentManagedThreadId == _uiThread;
            return Task.FromResult(OperationResult<ConfigurationPlan>.Success(new(Guid.NewGuid(), DateTimeOffset.Now,
                new("Test", Architecture.X64, true, []), new("test-user", SidValue.Parse("S-1-5-21-1-2-3-1001"), LocalUserState.Enabled, true),
                [new("DCOM", "启动和激活权限限制", "更新远程启动和远程激活权限", false)])));
        }
        public async Task<OperationResult<ConfigurationRunResult>> ExecuteAsync(Guid id, ConfigurationRequest request, CancellationToken token)
        {
            OnUiThread |= Environment.CurrentManagedThreadId == _uiThread;
            Token = token;
            var clock = Stopwatch.StartNew();
            token.Register(() => CancelledAt = clock.Elapsed.TotalSeconds);
            request.LocalizedProgress?.Report(BackendText.B("Configuration.DcomStep", BackendText.B("Acl.MachineLaunchRestriction")));
            Entered = true;
            return OperationResult<ConfigurationRunResult>.Success(await Finish.Task);
        }
    }
}
