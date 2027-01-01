using System.Globalization;
using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckStartupSplash(string? screenshotDirectory)
    {
        var type = typeof(MainForm).Assembly.GetType("DComEasy.App.StartupApplicationContext");
        Check(type is not null, "application must show a startup screen before constructing its main window");
        if (type is null) return;
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            UiText.Select(language);
            using var inspector = new SplashInspector();
            var factoryCalledAfterSplash = false;
            Func<MainForm> factory = () =>
            {
                factoryCalledAfterSplash = Application.OpenForms.Cast<Form>().Any(form => form.Name == "StartupSplash" && form.Visible);
                var path = Path.Combine(Path.GetTempPath(), "DComEasy.SplashTests", language);
                return new MainForm(new NeverWrite(), new NeverProbe(), inspector,
                    connectionLogPreferencePath: path + ".height", languagePreferencePath: path + ".language",
                    initialUiCulture: CultureInfo.GetCultureInfo(language));
            };
            using var context = (ApplicationContext)Activator.CreateInstance(type, PrivateInstance, null, [factory], null)!;
            var splash = context.MainForm!;
            try
            {
                Check(!Descendants(splash).OfType<Label>().Any(label => label.Text.StartsWith("[App.")),
                    "startup labels must be translated in both languages");
                if (screenshotDirectory is not null)
                {
                    Directory.CreateDirectory(screenshotDirectory);
                    using var shot = new Bitmap(splash.Width, splash.Height);
                    splash.DrawToBitmap(shot, splash.ClientRectangle);
                    shot.Save(Path.Combine(screenshotDirectory, "startup-" + language + ".png"));
                }
                PumpUntil(() => splash.IsDisposed, "startup must dismiss its splash without waiting for a diagnosis");
                Check(factoryCalledAfterSplash, "startup artwork must be visible before expensive form construction");
                var main = (MainForm)context.MainForm!;
                Check(main.Visible && Field<TabControl>(main, "MainTabs").SelectedIndex == 0,
                    "startup must finish on the default inspection page");
                Check(inspector.Calls == 0 && Field<DataGridView>(main, "InspectionGrid").Rows.Count == 0,
                    "startup must leave diagnosis results empty without calling the reader");
                Check(Field<Button>(main, "CheckButton").Enabled && !Field<bool>(main, "_isBusy"),
                    "startup must hand over an idle window ready for manual diagnosis");
                main.Hide();
                main.Show();
                Application.DoEvents();
                Check(inspector.Calls == 0, "restoring the main window must not trigger diagnosis");
                Field<Button>(main, "CheckButton").PerformClick();
                PumpUntil(() => inspector.Entered.IsSet, "manual diagnosis must work after the splash closes");
                Check(inspector.Calls == 1 && splash.IsDisposed, "manual diagnosis must not reopen the splash");
                inspector.Release.Set();
                PumpUntil(() => !Field<bool>(main, "_isBusy"), "manual diagnosis must finish");
                Check(Field<DataGridView>(main, "InspectionGrid").Rows.Count > 0,
                    "manual diagnosis must display component failures");
                main.Dispose();
            }
            finally { inspector.Release.Set(); }
        }
        UiText.Select("zh-CN");
        foreach (var action in new[] { "cancel", "minimize", "blocked-exit", "dispose" })
            CheckSplashClose(action, type);
    }

    private static void CheckSplashClose(string action, Type contextType)
    {
        using var inspector = new SplashInspector();
        var path = Path.Combine(Path.GetTempPath(), "DComEasy.SplashTests", "close-" + action);
        Func<MainForm> factory = () =>
        {
            var window = new MainForm(new NeverWrite(), new NeverProbe(), inspector,
                connectionLogPreferencePath: path + ".height", languagePreferencePath: path + ".language",
                initialUiCulture: CultureInfo.GetCultureInfo("zh-CN"));
            var preferenceType = typeof(MainForm).Assembly.GetType("DComEasy.App.ClosePreference")!;
            var preference = Activator.CreateInstance(preferenceType, PrivateInstance, null, [path + Guid.NewGuid()], null);
            typeof(MainForm).GetField("_closePreference", PrivateInstance)!.SetValue(window, preference);
            return window;
        };
        using var context = (ApplicationContext)Activator.CreateInstance(contextType, PrivateInstance, null, [factory], null)!;
        var splash = context.MainForm!;
        PumpUntil(() => splash.IsDisposed, "startup must finish before the close scenario");
        var main = (MainForm)context.MainForm!;
        Field<Button>(main, "CheckButton").PerformClick();
        PumpUntil(() => inspector.Entered.IsSet, "close scenario must start a manual inspection");
        var dialogs = 0;
        using var timer = new System.Windows.Forms.Timer { Interval = 30 };
        timer.Tick += (_, _) =>
        {
            foreach (var dialog in main.OwnedForms.Where(form => form.GetType().Name == "CloseChoiceDialog").ToArray())
            {
                timer.Stop();
                dialogs++;
                if (action == "minimize") ((Button)dialog.AcceptButton!).PerformClick();
                else
                {
                    var exit = Descendants(dialog).OfType<Button>().Single(button =>
                        button.Text == UiText.Get("App.CloseChoiceDialog.Exit"));
                    Check(!exit.Enabled, "manual inspection must retain the existing disabled-exit policy while busy");
                    if (action == "blocked-exit")
                    {
                        exit.PerformClick();
                        Check(dialog.DialogResult != DialogResult.OK, "disabled exit must not accept the close dialog");
                    }
                    dialog.Close();
                }
            }
        };
        timer.Start();
        try
        {
            if (action == "dispose") main.Dispose();
            else main.Close();
            timer.Stop();
            Check(dialogs == (action == "dispose" ? 0 : 1), action + ": closing during manual diagnosis must ask once");
            if (action == "dispose")
            {
                Check(main.IsDisposed && splash.IsDisposed, "disposing the main window must leave no startup window");
                PumpUntil(() => inspector.Finished.IsSet, "disposing the main window must cancel its manual check");
            }
            else
            {
                Check(!main.IsDisposed && main.Visible == (action != "minimize"), "manual diagnosis must respect cancel/minimize decisions");
                inspector.Release.Set();
                PumpUntil(() => !Field<bool>(main, "_isBusy"), "manual diagnosis must finish even when minimized");
                Check(main.Visible == (action != "minimize"), "background completion must not undo minimize-to-tray");
                main.Dispose();
            }
        }
        finally { inspector.Release.Set(); }
    }

    private sealed class SplashInspector : IMachineInspector, IDisposable
    {
        internal readonly ManualResetEventSlim Entered = new();
        internal readonly ManualResetEventSlim Release = new();
        internal readonly ManualResetEventSlim Finished = new();
        internal int Calls;

        public Task<OperationResult<MachineInspectionSnapshot>> InspectAsync(string? name, CancellationToken token) =>
            InspectAsync(name, token, null);

        public Task<OperationResult<MachineInspectionSnapshot>> InspectAsync(string? name, CancellationToken token,
            IProgress<MachineInspectionProgress>? progress)
        {
            Interlocked.Increment(ref Calls);
            progress?.Report(new(4, 8, LocalizedText.Raw("OPC Components")));
            Entered.Set();
            try
            {
                if (!Release.Wait(TimeSpan.FromSeconds(10), token)) throw new TimeoutException("UI failed to release the test reader");
                return Task.FromResult(OperationResult<MachineInspectionSnapshot>.Success(Snapshot() with
                {
                    Items = [new("OPCEnum", "OPCEnum", "not running", InspectionStatus.Failed, null)]
                }));
            }
            finally { Finished.Set(); }
        }

        public void Dispose() { Release.Set(); Entered.Dispose(); Release.Dispose(); Finished.Dispose(); }
    }
}
