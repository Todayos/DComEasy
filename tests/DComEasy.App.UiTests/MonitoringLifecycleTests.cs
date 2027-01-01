using DComEasy.App;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckMonitoringLifecycle()
    {
        var keys = new[]
        {
            "App.Monitoring.Menu", "App.Monitoring.New", "App.Monitoring.Trend", "App.Monitoring.Start",
            "App.Monitoring.Stop", "App.Monitoring.Add", "App.Monitoring.ErrorTitle", "App.Monitoring.NoData",
            "App.Monitoring.Collection.Waiting", "App.Monitoring.Collection.Starting",
            "App.Monitoring.Collection.Collecting", "App.Monitoring.Collection.Faulted",
            "App.Monitoring.Detection.NotStarted", "App.Monitoring.Detection.Detecting",
            "App.Monitoring.Detection.CollectingPostTrigger", "App.Monitoring.Detection.Stopped"
        };
        var original = UiText.Culture.Name;
        try
        {
            foreach (var culture in new[] { "en-US", "zh-CN" })
            {
                UiText.Select(culture);
                foreach (var key in keys)
                    Check(!string.IsNullOrWhiteSpace(UiText.Get(key)) && UiText.Get(key) != key,
                        $"monitoring resource {key} must exist in {culture}");
                using var page = new DComEasy.App.Monitoring.MonitoringPage([], []);
                Check(page.NewTaskButton.Text == (culture == "en-US" ? "New task" : "新建任务"),
                    "monitoring actions must follow the selected application language");
            }
        }
        finally { UiText.Select(original); }

        CheckMonitoringCloseConfirmation(confirmExit: true);
        CheckMonitoringCloseConfirmation(confirmExit: false);
        CheckMonitoringCloseConfirmation(confirmExit: true, closeAgainDuringShutdown: true);

        using var form = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector());
        var tabs = Field<TabControl>(form, "MainTabs");
        var monitoring = tabs.TabPages.Cast<TabPage>().Single(page => page.Name == "MonitoringPageTab");
        tabs.SelectedTab = monitoring;
        tabs.SelectedIndex = 0;
        form.WindowState = FormWindowState.Minimized;
        form.Hide();
        Check(!monitoring.IsDisposed && monitoring.Controls.Count == 1,
            "switching pages, minimizing, and hiding must not dispose monitoring UI or own collection lifetime");
    }

    private static void CheckMonitoringCloseConfirmation(bool confirmExit, bool closeAgainDuringShutdown = false)
    {
        var directory = Path.Combine(Path.GetTempPath(), "DComEasy.MonitoringCloseTests",
            closeAgainDuringShutdown ? "repeat-close" : confirmExit ? "exit" : "cancel");
        Directory.CreateDirectory(directory);
        var servicesType = typeof(DComEasy.App.Monitoring.MonitoringApplicationServices);
        var services = (DComEasy.App.Monitoring.MonitoringApplicationServices)Activator.CreateInstance(
            servicesType, PrivateInstance, null, [new RefreshTestLauncher()], null)!;
        var store = new DComEasy.App.Monitoring.MonitoringEventStore(Path.Combine(directory, "events"));
        servicesType.GetField("<TaskStore>k__BackingField", PrivateInstance)!.SetValue(services,
            new DComEasy.App.Monitoring.MonitoringTaskStore(Path.Combine(directory, "tasks")));
        servicesType.GetField("<EventStore>k__BackingField", PrivateInstance)!.SetValue(services, store);
        servicesType.GetField("<ReportQueue>k__BackingField", PrivateInstance)!.SetValue(services,
            new DComEasy.App.Monitoring.MonitoringReportQueue(store));
        var initialization = closeAgainDuringShutdown
            ? new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) : null;
        if (initialization is not null)
            servicesType.GetField("_initialization", PrivateInstance)!.SetValue(services, initialization.Task);
        using var window = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(),
            languagePreferencePath: Path.Combine(directory, "language.txt"),
            initialUiCulture: System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),
            monitoringServices: services);
        var preferenceType = typeof(MainForm).Assembly.GetType("DComEasy.App.ClosePreference")!;
        var preference = Activator.CreateInstance(preferenceType, PrivateInstance, null,
            [Path.Combine(directory, "close.txt")], null);
        typeof(MainForm).GetField("_closePreference", PrivateInstance)!.SetValue(window, preference);
        window.Show();
        Application.DoEvents();
        Field<Button>(window, "CheckButton").PerformClick();
        WaitForInspection(window);
        Field<DataGridView>(window, "PermissionsGrid").Rows[0].Cells["LocalAccess"].Value = true;
        Check(Field<bool>(window, "_hasConfigurationDraft"), "close regression must have an unapplied draft");
        var prompts = 0;
        using var timer = new System.Windows.Forms.Timer { Interval = 20 };
        timer.Tick += (_, _) =>
        {
            foreach (var dialog in window.OwnedForms.Where(item => item.Modal).ToArray())
            {
                prompts++;
                if (prompts == 1 && confirmExit)
                    Descendants(dialog).OfType<Button>().Single(button =>
                        button.Text == UiText.Get("App.CloseChoiceDialog.DiscardAndExit")).PerformClick();
                else
                    dialog.Close();
            }
        };
        try
        {
            timer.Start();
            window.Close();
            if (closeAgainDuringShutdown)
            {
                window.Close();
                initialization!.SetResult();
            }
            var until = DateTime.UtcNow.AddSeconds(5);
            while (confirmExit && !window.IsDisposed && prompts < 2 && DateTime.UtcNow < until)
            {
                Application.DoEvents();
                Thread.Sleep(5);
            }
            Check(prompts == 1, "monitoring shutdown must not ask for the same exit confirmation twice");
            Check(window.IsDisposed == confirmExit,
                "confirmed exit must finish closing; cancelling the initial prompt must retain the window");
            Check(Field<bool>(services, "_disposed") == confirmExit,
                "monitoring services must be disposed only after exit is confirmed");
        }
        finally
        {
            timer.Stop();
            initialization?.TrySetResult();
            window.Dispose();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

}
