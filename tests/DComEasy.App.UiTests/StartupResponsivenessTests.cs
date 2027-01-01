using System.Diagnostics;
using System.Globalization;
using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Environment;

internal static partial class Program
{
    private static void CheckBackgroundInspection(string? screenshotDirectory = null)
    {
        using var painted = new ManualResetEventSlim();
        using var inspector = new GatedInspector(painted);
        using var window = CreateStartupWindow(inspector);
        var uiThread = System.Environment.CurrentManagedThreadId;
        var grid = Field<DataGridView>(window, "InspectionGrid");
        grid.Paint += (_, _) => painted.Set();
        window.Show();
        try
        {
            PumpUntil(() => painted.IsSet, "startup must paint without starting inspection");
            Check(inspector.Calls == 0, "opening the window must not run a diagnostic reader");
            Check(Field<Button>(window, "CheckButton").Enabled && !Field<bool>(window, "_isBusy"),
                "startup must be ready for a manual diagnosis without waiting for a reader");
            Check(grid.Rows.Count == 0 && !Field<Button>(window, "ExportReportButton").Enabled,
                "startup must not display or export results before a manual diagnosis");
            Field<Button>(window, "CheckButton").PerformClick();
            PumpUntil(() => inspector.Entered.IsSet, "clicking Start diagnosis must start inspection");
            Check(inspector.ThreadId != uiThread, "synchronous inspection must not execute on the UI thread");
            Check(inspector.PaintedAtStart, "inspection page must paint before the first inspection starts");
            Check(!inspector.TimedOut, "showing the window must not wait for inspection completion");
            Check(window.Visible && Field<TabControl>(window, "MainTabs").SelectedIndex == 0,
                "startup must show the complete default inspection page");
            Check(!Field<Button>(window, "CheckButton").Enabled && !Field<Button>(window, "ConfigureButton").Enabled,
                "inspection must disable duplicate checks and configuration until it finishes");
            var pulse = false;
            window.BeginInvoke(() => pulse = true);
            PumpUntil(() => pulse, "UI messages must be processed while inspection is blocked");
            var resized = false;
            window.Resize += (_, _) => resized = true;
            window.Width += 24;
            Check(resized, "window must remain resizable while inspecting");
            if (screenshotDirectory is not null)
            {
                Directory.CreateDirectory(screenshotDirectory);
                using var screenshot = new Bitmap(window.Width, window.Height);
                window.DrawToBitmap(screenshot, window.ClientRectangle);
                screenshot.Save(Path.Combine(screenshotDirectory, "startup-check-running.png"));
            }
            Field<TabControl>(window, "MainTabs").SelectedIndex = 2;
            Application.DoEvents();
            Check(Field<TabControl>(window, "MainTabs").SelectedIndex == 2,
                "navigation must respond while the background inspection is blocked");
        }
        finally { inspector.Release.Set(); }
        WaitForInspection(window);
        Check(grid.Rows.Count > 0, "background results must populate the inspection table on the UI thread");
        Check(Field<TabControl>(window, "MainTabs").SelectedIndex == 2,
            "finishing a manual check must not switch away from the user's selected page");

        window.Hide();
        window.Show();
        Application.DoEvents();
        Check(inspector.Calls == 1, "restoring the window must not repeat automatic inspection");
        Field<TabControl>(window, "MainTabs").SelectedIndex = 0;
        inspector.Entered.Reset();
        inspector.Release.Reset();
        Field<Button>(window, "CheckButton").PerformClick();
        try
        {
            PumpUntil(() => inspector.Entered.IsSet, "manual inspection must start");
            Check(inspector.ThreadId != uiThread && !inspector.TimedOut,
                "manual recheck must also leave the UI thread responsive");
            Field<Button>(window, "CheckButton").PerformClick();
            Check(inspector.Calls == 2, "repeated clicks must not start overlapping checks");
        }
        finally { inspector.Release.Set(); }
        WaitForInspection(window);
        Check(Field<Button>(window, "CheckButton").Enabled, "check button must recover after background inspection");
        window.Hide();
        CheckDisposeDuringInspection();
    }

    private static void CheckDisposeDuringInspection()
    {
        using var painted = new ManualResetEventSlim(true);
        using var inspector = new GatedInspector(painted);
        using var window = CreateStartupWindow(inspector);
        var uiErrors = new List<Exception>();
        ThreadExceptionEventHandler handler = (_, e) => uiErrors.Add(e.Exception);
        Application.ThreadException += handler;
        try
        {
            window.Show();
            Field<Button>(window, "CheckButton").PerformClick();
            PumpUntil(() => inspector.Entered.IsSet, "disposal test inspection must start");
            window.Dispose();
            Check(inspector.Token.IsCancellationRequested, "disposing a window must cancel its in-flight inspection");
            inspector.Release.Set();
            PumpUntil(() => inspector.Finished.IsSet, "background reader must finish without touching a disposed window");
            var deadline = Stopwatch.StartNew();
            while (deadline.ElapsedMilliseconds < 200)
            {
                Application.DoEvents();
                Thread.Sleep(1);
            }
            Check(uiErrors.Count == 0, "late background completion must not update disposed controls or show an error dialog");
            Check(Field<MachineInspectionSnapshot?>(window, "_lastInspection") is null,
                "cancelled late results must not be accepted by the disposed window");
        }
        finally
        {
            inspector.Release.Set();
            Application.ThreadException -= handler;
        }
    }

    private static MainForm CreateStartupWindow(IMachineInspector inspector)
    {
        var path = Path.Combine(Path.GetTempPath(), "DComEasy.StartupTests", "preferences");
        return new MainForm(new NeverWrite(), new NeverProbe(), inspector,
            connectionLogPreferencePath: path + ".log-height",
            languagePreferencePath: path + ".language", initialUiCulture: CultureInfo.GetCultureInfo("zh-CN"));
    }

    private static void WaitForInspection(MainForm window) => PumpUntil(
        () => Field<bool>(window, "_inspectionCompleted") && !Field<bool>(window, "_isBusy"),
        "inspection must finish and render its result");

    private static void PumpUntil(Func<bool> condition, string failure)
    {
        var timeout = Stopwatch.StartNew();
        while (!condition() && timeout.Elapsed < TimeSpan.FromSeconds(5))
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }
        Check(condition(), failure);
    }

    // Only the OS reader is replaced; the real form, presenter, paint and message loop run.
    private sealed class GatedInspector(ManualResetEventSlim painted) : IMachineInspector, IDisposable
    {
        internal readonly ManualResetEventSlim Entered = new();
        internal readonly ManualResetEventSlim Release = new();
        internal readonly ManualResetEventSlim Finished = new();
        internal int ThreadId;
        internal int Calls;
        internal bool PaintedAtStart;
        internal bool TimedOut;
        internal CancellationToken Token;

        public Task<OperationResult<MachineInspectionSnapshot>> InspectAsync(string? name, CancellationToken token)
        {
            ThreadId = System.Environment.CurrentManagedThreadId;
            Token = token;
            PaintedAtStart = painted.IsSet;
            Interlocked.Increment(ref Calls);
            Entered.Set();
            TimedOut = !Release.Wait(TimeSpan.FromSeconds(3));
            // Deliberately emulate a synchronous native reader that cannot observe cancellation.
            Finished.Set();
            return Task.FromResult(OperationResult<MachineInspectionSnapshot>.Success(Snapshot()));
        }

        public void Dispose()
        {
            Release.Set();
            Entered.Dispose();
            Release.Dispose();
            Finished.Dispose();
        }
    }
}
