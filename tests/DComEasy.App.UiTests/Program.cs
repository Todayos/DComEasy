using System.Reflection;
using System.Globalization;
using DComEasy.Core.Localization;
using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Configuration;
using DComEasy.Core.Connections;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Core.Users;

internal static partial class Program
{
    private static readonly List<string> Failures = [];
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    [STAThread]
    private static int Main(string[] args)
    {
        if ((args.Contains("--sidebar-contact-only") || args.Contains("--release-screenshots") || args.Contains("--progress-only")
             || args.Contains("--monitoring-visual-only") || args.Contains("--tool-layout-only")
             || args.Contains("--config-preview-only") || args.Contains("--text-overflow-only")
             || args.Contains("--dialog-scroll-only") || args.Contains("--report-only"))
            && !UseIsolatedSidebarDesktop()) return 1;
        Application.SetColorMode(SystemColorMode.Classic);
        ApplicationConfiguration.Initialize();
        Control.CheckForIllegalCrossThreadCalls = true;
        var result = 1;
        EventHandler? run = null;
        run = (_, _) =>
        {
            Application.Idle -= run;
            try { result = RunTests(args); }
            finally { Application.ExitThread(); }
        };
        Application.Idle += run;
        Application.Run();
        return result;
    }

    private static void CheckDefaultLanguage()
    {
        var original = CultureInfo.CurrentUICulture;
        var language = UiText.Culture.Name;
        var path = Path.Combine(Path.GetTempPath(), $"DComEasy-language-{Guid.NewGuid():N}.txt");
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
            using var first = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(),
                languagePreferencePath: path);
            Check(UiText.Culture.Name == "en-US" && Field<Button>(first, "CheckButton").Text == "Start diagnosis",
                "a clean profile must start in English even on a Chinese Windows desktop");
            File.WriteAllText(path, "zh-CN");
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            using var next = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(),
                languagePreferencePath: path);
            Check(UiText.Culture.Name == "zh-CN" && Field<Button>(next, "CheckButton").Text == "开始诊断",
                "a saved language must override the default");
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
            UiText.Select(language);
            File.Delete(path);
        }
    }

    private static int RunTests(string[] args)
    {
        if (args.Contains("--progress-only"))
        {
            try { CheckOperationProgress(args.Skip(1).FirstOrDefault(), args.Contains("--real-timeouts")); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Progress checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--guides-only"))
        {
            try { CheckTroubleshootingGuides(args.Skip(1).FirstOrDefault()); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Troubleshooting checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--dialog-scroll-only"))
        {
            try { CheckDialogScrolling(args.Skip(1).FirstOrDefault()); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Dialog scrolling checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--text-overflow-only"))
        {
            try { CheckTextOverflowLayout(args.Skip(1).FirstOrDefault()); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Text overflow checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--monitoring-visual-only"))
        {
            try { CheckMonitoringVisual(); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Monitoring visual checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--monitoring-storage-only"))
        {
            try { CheckMonitoringStorage(); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Monitoring storage checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--monitoring-report-only"))
        {
            try { CheckMonitoringReport(); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Monitoring report checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--monitoring-report-queue-only"))
        {
            try { Task.Run(CheckMonitoringReportQueueAsync).GetAwaiter().GetResult(); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Monitoring report queue checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--monitoring-ui-only"))
        {
            try { CheckMonitoringUi(); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Monitoring UI checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--monitoring-lifecycle-only"))
        {
            try { CheckMonitoringLifecycle(); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Monitoring lifecycle checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--release-screenshots"))
        {
            try { CaptureReleaseScreenshots(args[1], args[2]); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            File.WriteAllLines(Path.Combine(args[1], "capture-" + args[2] + ".log"), Failures);
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--sidebar-contact-only"))
        {
            try { CheckSidebarContact(args.Skip(1).FirstOrDefault(), args.Skip(2).FirstOrDefault() ?? "zh-CN"); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Sidebar contact checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--inspection-help-only"))
        {
            try { CheckInspectionHelp(args.Skip(1).FirstOrDefault()); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Inspection help checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--network-scope-width-only"))
        {
            try { CheckNetworkScopeWidth(args.Skip(1).FirstOrDefault()); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Network scope width checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--connection-tabs-only"))
        {
            try { CheckConnectionTabs(); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Connection tab checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--authentication-choice-only"))
        {
            try { CheckAuthenticationChoiceRetention(); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Authentication choice checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--font-surfaces-only"))
        {
            try { CheckFontSurfaces(); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Font surface checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--bundled-font-only"))
        {
            try { CheckBundledFont(); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Bundled font checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--font-rendering-only"))
        {
            try { CheckFontRendering(args.Skip(1).FirstOrDefault()); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Font rendering checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--text-padding-only"))
        {
            try { CheckTextVerticalPadding(); }
            catch (Exception exception) { Failures.Add(exception.ToString()); }
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Text padding checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--summary-render-only"))
        {
            CheckSummaryValueRendering(args.Skip(1).FirstOrDefault());
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Summary rendering checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--firewall-alignment-only"))
        {
            CheckFirewallAlignment();
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Firewall alignment checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--permission-layout-only"))
        {
            CheckPermissionLayout();
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Permission layout checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--scroll-only"))
        {
            using var owner = new Form();
            owner.Show();
            CheckHorizontalScrollPainting(owner);
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Scroll painting checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--opc-nodes-only"))
        {
            CheckOpcNodes(args.Skip(1).FirstOrDefault());
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"OPC node checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--version-only"))
        {
            CheckAppVersion(args.Skip(1).FirstOrDefault());
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Version checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--tool-layout-only"))
        {
            CheckToolPageLayout(args.Skip(1).FirstOrDefault());
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Tool page layout checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--config-preview-only"))
        {
            CheckConfigurationPreviewEntry();
            CheckConfigurationTransfer();
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Configuration preview checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--copy-only"))
        {
            CheckGridCopy(args.Skip(1).FirstOrDefault());
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Grid copy checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--network-only"))
        {
            CheckNetworkTools(args.Skip(1).FirstOrDefault());
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Network tools checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--columns-only"))
        {
            CheckGridContentPriority(args.Skip(1).FirstOrDefault());
            CheckInspectionHeaderStability();
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Grid column checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--theme-only"))
        {
            CheckLightTheme(args.Skip(1).FirstOrDefault());
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Light theme checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--admin-startup-only"))
        {
            CheckAdministratorStartup();
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Administrator startup checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--report-only"))
        {
            CheckReportEntry();
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Diagnostic report checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--splash-only"))
        {
            CheckStartupSplash(args.Skip(1).FirstOrDefault());
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Startup splash checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (args.Contains("--startup-only"))
        {
            CheckBackgroundInspection(args.Skip(1).FirstOrDefault());
            foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
            Console.WriteLine($"Startup responsiveness checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        if (!args.Contains("--icon-only"))
        {
            CheckDefaultLanguage();
            CheckLightTheme();
            CheckAdministratorStartup();
            CheckBackgroundInspection();
            CheckStartupSplash(null);
            CheckReportEntry();
        }
        if (!args.Contains("--icon-only"))
        {
            CheckAppVersion();
            CheckConfigurationTransfer();
            CheckNetworkTools();
            CheckTroubleshootingGuides();
            CheckOpcNodes();
            CheckWindowContextMenu();
            CheckGridCopy();
            CheckToolPageLayout();
        }
        var logPreferencePath = Path.Combine(Path.GetTempPath(), "DComEasy.UiTests-" + Guid.NewGuid(), "log-height.txt");
        using var form = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(),
            connectionLogPreferencePath: logPreferencePath,
            languagePreferencePath: logPreferencePath + ".language", initialUiCulture: CultureInfo.GetCultureInfo("zh-CN"),
            connectionHistoryDirectory: Path.Combine(Path.GetTempPath(), "DComEasy.UiTests.empty-history"));
        CheckApplicationIcon(form, args.Contains("--icon-only") ? args.Skip(1).FirstOrDefault() : null);
        if (args.Contains("--icon-only"))
        {
            foreach (var failure in Failures) Console.Error.WriteLine(failure);
            Console.WriteLine($"Application icon checks: {Failures.Count} failure(s)");
            return Failures.Count == 0 ? 0 : 1;
        }
        form.Show();
        Application.DoEvents();
        Field<Button>(form, "CheckButton").PerformClick();
        WaitForInspection(form);
        Check(!Descendants(form).OfType<Button>().Any(button => button.Text is "放弃本次修改" or "Discard Changes"),
            "configuration page must not expose a discard-changes action");
        Check(!Descendants(form).OfType<Label>().Any(label => label.Text == "仅展示文档规定且会影响 OPC DA 的检查项"),
            "basic configuration must not display a redundant subtitle");
        Check(!Descendants(form).OfType<ComboBox>().Any(control => control.Name == "LanguageComboBox"),
            "language entry must not use a repositioned native combo popup");
        var languageEntry = Field<Control>(form, "LanguageSelectorControl");
        Check(form.PointToClient(languageEntry.PointToScreen(Point.Empty)).Y > form.ClientSize.Height * .7,
            "language entry must sit in the sidebar footer, separate from primary navigation");
        var languageMenu = Field<ContextMenuStrip>(languageEntry, "_menu");
        var locationChanges = 0;
        ToolStripDropDownCloseReason? lastLanguageCloseReason = null;
        languageMenu.LocationChanged += (_, _) => locationChanges++;
        languageMenu.Closed += (_, e) => lastLanguageCloseReason = e.CloseReason;
        typeof(Control).GetMethod("OnClick", PrivateInstance)!.Invoke(languageEntry, [EventArgs.Empty]);
        Application.DoEvents();
        Check(languageMenu.Visible, "language menu must be visible after one click");
        var languagePopup = languageMenu.Bounds;
        var languageOrigin = languageEntry.PointToScreen(Point.Empty);
        Check(languagePopup.Bottom <= languageOrigin.Y,
            "language menu must open upward without covering its trigger");
        Check(languagePopup.Left == languageOrigin.X && languagePopup.Right - languagePopup.Left == languageEntry.Width,
            "language menu must align with both edges of its trigger");
        Check(locationChanges <= 1, "language menu must be shown at its final position without a visible relocation frame");
        var languageItems = languageMenu.Items.OfType<ToolStripMenuItem>().ToArray();
        Check(languageItems.Length == LanguageCatalog.All.Count && languageItems[^1].Checked,
            "the current language must be the menu item nearest to the footer trigger");
        if (args.Length > 0)
        {
            Directory.CreateDirectory(args[0]);
            using var shot = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
            using (var graphics = Graphics.FromImage(shot))
                graphics.CopyFromScreen(form.PointToScreen(Point.Empty), Point.Empty, form.ClientSize);
            shot.Save(Path.Combine(args[0], "language-menu-open.png"));
        }
        languageMenu.Close();
        Application.DoEvents();
        for (var repeat = 1; repeat <= 3; repeat++)
        {
            typeof(Control).GetMethod("OnClick", PrivateInstance)!.Invoke(languageEntry, [EventArgs.Empty]);
            Application.DoEvents();
            Check(languageMenu.Visible, $"language menu repeat {repeat} must remain visible");
            Check(languageMenu.Items.Cast<ToolStripItem>().All(item =>
                    item.Available && item.Bounds.Width > 0 && item.Bounds.Height > 0
                    && languageMenu.DisplayRectangle.IntersectsWith(item.Bounds)),
                $"language menu repeat {repeat} must retain laid-out selectable items");
            languageMenu.Close();
            Application.DoEvents();
        }
        var languageClickEvents = new List<string>();
        languageEntry.MouseDown += (_, _) => languageClickEvents.Add("mouse-down");
        languageEntry.Click += (_, _) => languageClickEvents.Add("click");
        languageEntry.DoubleClick += (_, _) => languageClickEvents.Add("double-click");
        languageMenu.Opening += (_, _) => languageClickEvents.Add("opening");
        languageMenu.Opened += (_, _) => languageClickEvents.Add("opened");
        languageMenu.Closing += (_, e) => languageClickEvents.Add("closing:" + e.CloseReason);
        languageMenu.Closed += (_, e) => languageClickEvents.Add("closed:" + e.CloseReason);
        form.Activate();
        for (var click = 1; click <= 7; click++)
        {
            ClickControl(languageEntry);
            var expectedVisible = click % 2 == 1;
            languageClickEvents.Add($"after-{click}:{languageMenu.Visible}");
            Check(languageMenu.Visible == expectedVisible,
                $"language trigger click {click} must {(expectedVisible ? "open" : "close")} the menu without selecting an item " +
                $"(reason: {lastLanguageCloseReason}, suppress: {Field<bool>(languageEntry, "_suppressNextClick")}, events: {string.Join(",", languageClickEvents)})");
            if (expectedVisible)
                Check(languageMenu.Items.Cast<ToolStripItem>().All(item =>
                        item.Available && item.Bounds.Width > 0 && item.Bounds.Height > 0),
                    $"language trigger click {click} must show every selectable item");
        }
        languageMenu.Close();
        Application.DoEvents();
        var themeButtonType = typeof(MainForm).Assembly.GetType("DComEasy.App.ThemedButton")!;
        foreach (var kind in new[] { "Primary", "DialogPrimary" })
        {
            using var button = (Button)Activator.CreateInstance(themeButtonType, nonPublic: true)!;
            var kindProperty = themeButtonType.GetProperty("Kind", PrivateInstance)!;
            kindProperty.SetValue(button, Enum.Parse(kindProperty.PropertyType, kind));
            foreach (var phase in new[] { "normal", "hover", "pressed" })
            {
                if (phase == "hover") typeof(Control).GetMethod("OnMouseEnter", PrivateInstance)!.Invoke(button, [EventArgs.Empty]);
                if (phase == "pressed") typeof(Control).GetMethod("OnMouseDown", PrivateInstance)!.Invoke(button,
                    [new MouseEventArgs(MouseButtons.Left, 1, 8, 8, 0)]);
                Readable((Color)themeButtonType.GetProperty("EffectiveForegroundColor", PrivateInstance)!.GetValue(button)!,
                    (Color)themeButtonType.GetProperty("EffectiveBackgroundColor", PrivateInstance)!.GetValue(button)!, kind + " " + phase);
                Check((Color)themeButtonType.GetProperty("EffectiveForegroundColor", PrivateInstance)!.GetValue(button)! == Color.White,
                    kind + " " + phase + " must retain white readable text");
            }
        }
        Check(!Descendants(form).OfType<Button>().Any(button => button.Text == "关闭行为设置"),
            "sidebar must not expose a separate close-settings button");
        Check(!Descendants(form).OfType<Label>().Any(label => label.Text == "检查、配置和系统操作的实时输出"),
            "log description must move from a permanent line to a help tooltip");
        Check(!Descendants(form).OfType<Label>().Any(label => label.Text.StartsWith("操作结束")),
            "log area must not include the redundant completion status row");
        Check(Descendants(form).Any(control => control.Name == "LogHelpLabel"),
            "log header must expose a question-mark help target");
        var helpTarget = Descendants(form).FirstOrDefault(control => control.Name == "LogHelpLabel");
        if (helpTarget is not null)
        {
            Check(helpTarget.Cursor == Cursors.Default,
                "hovering log help must not add a second question mark to the mouse pointer");
            using var helpImage = new Bitmap(helpTarget.Width, helpTarget.Height);
            helpTarget.DrawToBitmap(helpImage, helpTarget.ClientRectangle);
            var ringPixels = 0;
            for (var y = 0; y < helpImage.Height; y++)
            for (var x = 0; x < helpImage.Width; x++)
            {
                var dx = (x - (helpImage.Width - 1) / 2d) * 96 / helpTarget.DeviceDpi;
                var dy = (y - (helpImage.Height - 1) / 2d) * 96 / helpTarget.DeviceDpi;
                var radius = Math.Sqrt(dx * dx + dy * dy);
                if (radius >= 6 && radius <= 8 && Math.Abs(dx) >= 5
                    && Contrast(helpImage.GetPixel(x, y), helpTarget.BackColor) >= 3)
                    ringPixels++;
            }
            Check(ringPixels >= 12, "log help must render an enclosing circle, not a bare question-mark character");
            Check(Field<ToolTip>(form, "_logHelpToolTip").GetToolTip(helpTarget)?.Contains("实时输出") == true,
                "hover help must retain the log description");
            Check(Field<ToolTip>(form, "_logHelpToolTip").OwnerDraw,
                "hover text popup must use the application theme rather than the system tooltip");
        }
        var tabs = Field<TabControl>(form, "MainTabs");
        foreach (var page in new[] { 0, 1, 2 })
        {
            tabs.SelectedIndex = page;
            Check(!Field<TextBox>(form, "OperationLogTextBox").Visible, "all pages must start with logs collapsed");
        }
        tabs.SelectedIndex = 2;
        var logToggle = Descendants(form).OfType<Button>()
            .FirstOrDefault(button => button.Name == "LogToggleButton");
        Check(logToggle is not null, "connection page must provide a log expander");
        Check(!Field<TextBox>(form, "OperationLogTextBox").Visible,
            "connection logs must start collapsed");
        if (logToggle is not null)
        {
            Check((bool)typeof(Control).GetMethod("GetStyle", PrivateInstance)!
                    .Invoke(logToggle, [ControlStyles.UserPaint])!,
                "handle creation must preserve custom log icon painting instead of a blank native button");
            var logTip = Field<ToolTip>(form, "_logToggleToolTip");
            Check(!string.IsNullOrEmpty(logTip.GetToolTip(logToggle)), "collapsed log entry must explain its action on hover");
            Check(logToggle.Width * 96d / logToggle.DeviceDpi <= 32,
                "log entry must retain a compact control footprint at each DPI");
            Check(logToggle.Text.Length == 0 && logToggle.Width <= 44 && logToggle.Height <= 56,
                "log entry must remain an icon beside the labelled activity bar");
            foreach (var page in new[] { 0, 1, 2 })
            {
                tabs.SelectedIndex = page;
                logToggle.PerformClick();
                Check(string.IsNullOrEmpty(logTip.GetToolTip(logToggle)) && !logTip.Active,
                    "expanded log entry must disable hover text, including an already visible tooltip");
                Check(Field<TextBox>(form, "OperationLogTextBox").Visible
                    && !Descendants(form).OfType<SplitContainer>().Single().IsSplitterFixed,
                    "every page must allow expanding and resizing its log panel");
                logToggle.PerformClick();
                Check(logTip.Active && !string.IsNullOrEmpty(logTip.GetToolTip(logToggle)),
                    "collapsing logs must restore the hover hint on every page");
            }
            logToggle.PerformClick();
            Check(Field<TextBox>(form, "OperationLogTextBox").Visible, "expand must reveal logs");
            var split = Descendants(form).OfType<SplitContainer>().Single();
            Check(!split.IsSplitterFixed && split.Panel2MinSize > 32, "expanded logs must be draggable with a minimum height");
            split.SplitterDistance -= 40;
            var adjustedHeight = split.Panel2.Height;
            Check(File.Exists(logPreferencePath), "dragged log height must be persisted");
            logToggle.PerformClick();
            tabs.SelectedIndex = 0;
            Check(!Field<TextBox>(form, "OperationLogTextBox").Visible, "inspection logs must also start collapsed");
            tabs.SelectedIndex = 2;
            Check(!Field<TextBox>(form, "OperationLogTextBox").Visible, "returning to connection must preserve collapsed state");
            logToggle.PerformClick();
            Check(split.Panel2.Height == adjustedHeight, "expanding again must restore adjusted height");
            var originalSize = form.Size;
            form.Size = form.MinimumSize;
            Application.DoEvents();
            Check(split.Panel1.Height >= split.Panel1MinSize && split.Panel2.Height >= split.Panel2MinSize,
                "small window must retain minimum result and log heights");
            form.Size = originalSize;
            logToggle.PerformClick();
            using var reopened = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(),
                connectionLogPreferencePath: logPreferencePath,
                languagePreferencePath: logPreferencePath + ".language", initialUiCulture: CultureInfo.GetCultureInfo("zh-CN"));
            reopened.Show();
            Application.DoEvents();
            Field<Button>(reopened, "CheckButton").PerformClick();
            WaitForInspection(reopened);
            Field<TabControl>(reopened, "MainTabs").SelectedIndex = 2;
            Check(!Field<TextBox>(reopened, "OperationLogTextBox").Visible, "reopened connection logs must still start collapsed");
            Descendants(reopened).OfType<Button>().Single(button => button.Name == "LogToggleButton").PerformClick();
            Check(Descendants(reopened).OfType<SplitContainer>().Single().Panel2.Height == adjustedHeight,
                "reopened app must restore saved expanded log height");
            reopened.Hide();
            form.Activate();
        }
        foreach (var name in new[] { "HostTextBox", "ClsidTextBox" })
        {
            var input = Field<TextBox>(form, name);
            var placeholder = input.PlaceholderText;
            Check(!string.IsNullOrWhiteSpace(placeholder), name + " must show an example");
            Check(input.Text.Length == 0, name + " placeholder must not become submitted text");
            typeof(Control).GetMethod("OnEnter", PrivateInstance)!.Invoke(input, [EventArgs.Empty]);
            Check(input.PlaceholderText.Length == 0, name + " must hide example on focus");
            typeof(Control).GetMethod("OnLeave", PrivateInstance)!.Invoke(input, [EventArgs.Empty]);
            Check(input.PlaceholderText == placeholder, name + " must restore example on blur");
            input.Text = "user-value";
            typeof(Control).GetMethod("OnEnter", PrivateInstance)!.Invoke(input, [EventArgs.Empty]);
            typeof(Control).GetMethod("OnLeave", PrivateInstance)!.Invoke(input, [EventArgs.Empty]);
            Check(input.Text == "user-value", name + " focus changes must preserve entered values");
            input.Clear();
        }
        var progIdInput = Field<Control>(form, "ProgIdTextBox");
        Check(!progIdInput.Controls.OfType<TextBox>().Single().ReadOnly,
            "ProgID must remain editable while supporting discovered server choices");
        if (args.Length > 0)
        {
            Directory.CreateDirectory(args[0]);
            Field<Button>(form, "TestConnectionButton").Focus();
            Application.DoEvents();
            using var screenshot = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(screenshot, new Rectangle(Point.Empty, form.Size));
            screenshot.Save(Path.Combine(args[0], "connection-placeholders.png"));
            form.Activate();
            form.Refresh();
            Application.DoEvents();
            using var screen = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
            using (var graphics = Graphics.FromImage(screen))
                graphics.CopyFromScreen(form.PointToScreen(Point.Empty), Point.Empty, form.ClientSize);
            screen.Save(Path.Combine(args[0], "connection-placeholders-screen.png"));
            if (logToggle is not null)
            {
                logToggle.PerformClick();
                form.Refresh();
                Application.DoEvents();
                using (var graphics = Graphics.FromImage(screen))
                    graphics.CopyFromScreen(form.PointToScreen(Point.Empty), Point.Empty, form.ClientSize);
                screen.Save(Path.Combine(args[0], "connection-log-expanded.png"));
                logToggle.PerformClick();
            }
        }
        tabs.SelectedIndex = 1;
        if (args.Length > 0)
        {
            form.Refresh();
            Application.DoEvents();
            using var screen = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
            using (var graphics = Graphics.FromImage(screen))
                graphics.CopyFromScreen(form.PointToScreen(Point.Empty), Point.Empty, form.ClientSize);
            screen.Save(Path.Combine(args[0], "configuration-screen.png"));
            if (helpTarget is not null)
            {
                logToggle?.PerformClick();
                var tip = Field<ToolTip>(form, "_logHelpToolTip");
                var tipPainted = false;
                tip.Draw += (_, _) => tipPainted = true;
                tip.Show(tip.GetToolTip(helpTarget), helpTarget, 0, helpTarget.Height + 4, 3000);
                var paintWait = System.Diagnostics.Stopwatch.StartNew();
                while (paintWait.ElapsedMilliseconds < 400)
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                Check(tipPainted, "visible hover popup must render through the themed drawing handler");
                using (var graphics = Graphics.FromImage(screen))
                    graphics.CopyFromScreen(form.PointToScreen(Point.Empty), Point.Empty, form.ClientSize);
                screen.Save(Path.Combine(args[0], "log-help-tooltip.png"));
                tip.Hide(helpTarget);
                logToggle?.PerformClick();
            }
        }
        var protocols = Field<DataGridView>(form, "ProtocolsGrid");
        Check(protocols.Height > protocols.ColumnHeadersHeight + 64,
            $"section headers must leave room for protocol rows (grid={protocols.Height}, header={protocols.ColumnHeadersHeight}, form={form.ClientSize})");
        Check(protocols.Rows[0].Cells["ProtocolSelected"].InheritedStyle.Alignment == DataGridViewContentAlignment.MiddleLeft,
            "protocol checkboxes must align left like their header and adjacent columns");
        Check(!Descendants(form).OfType<Button>().Any(button => button.Text is "上移" or "下移"),
            "protocol ordering must not expose move buttons");
        using var beforeDrag = new Bitmap(protocols.Width, protocols.Height);
        protocols.DrawToBitmap(beforeDrag, protocols.ClientRectangle);
        DragProtocol(protocols, 1, 0, duringDrag: () =>
        {
            using var dragging = new Bitmap(protocols.Width, protocols.Height);
            protocols.DrawToBitmap(dragging, protocols.ClientRectangle);
            var headerChanges = 0;
            for (var y = 0; y < protocols.ColumnHeadersHeight; y++)
                for (var x = 0; x < dragging.Width; x++)
                    if (dragging.GetPixel(x, y) != beforeDrag.GetPixel(x, y)) headerChanges++;
            Check(headerChanges == 0, $"drag overlay must not change header pixels (changed: {headerChanges})");
            var overlayBounds = protocols.GetRowDisplayRectangle(0, true);
            foreach (DataGridViewColumn column in protocols.Columns)
            {
                var cell = protocols.GetCellDisplayRectangle(column.Index, 0, true);
                var changedPixels = 0;
                for (var y = overlayBounds.Top; y < Math.Min(overlayBounds.Bottom, dragging.Height); y++)
                for (var x = Math.Max(0, cell.Left); x < Math.Min(cell.Right, dragging.Width); x++)
                    if (dragging.GetPixel(x, y) != beforeDrag.GetPixel(x, y)) changedPixels++;
                Check(changedPixels > 100, "dragged row shadow must retain the " + column.Name
                    + $" column at its original width (changed={changedPixels}, overlay={overlayBounds}, grid={dragging.Size}, cell={cell})");
            }
            var sourceBounds = protocols.GetRowDisplayRectangle(1, true);
            var distantChanges = 0;
            for (var y = protocols.ColumnHeadersHeight; y < dragging.Height; y++)
            for (var x = 0; x < dragging.Width; x++)
                if (!overlayBounds.Contains(x, y) && !sourceBounds.Contains(x, y)
                    && dragging.GetPixel(x, y) != beforeDrag.GetPixel(x, y)) distantChanges++;
            Check(distantChanges == 0, "drag shadow must stay row-height and follow the pointer, not become a tall detached card");
            if (args.Length > 0) dragging.Save(Path.Combine(args[0], "protocol-drag-feedback.png"));
        });
        Check(Convert.ToString(protocols.Rows[0].Cells["ProtocolCode"].Value) == "ncacn_np",
            "dragging must change protocol priority");
        Check(form.GetBasicConfigurationRequest().Protocols!.SequenceEqual(new[] { "ncacn_np", "ncacn_ip_tcp" }),
            "configuration request must preserve the dragged protocol order");
        Check(protocols.Rows.Cast<DataGridViewRow>().All(row => row.Cells["ProtocolSelected"].Value is true),
            "dragging must preserve protocol enabled choices");
        DragProtocol(protocols, 0, 1, after: true);
        Check(!Field<bool>(form, "_hasConfigurationDraft"), "restoring protocol order must clear the draft marker");
        Check(form.GetBasicConfigurationRequest().Protocols is null
            && protocols.Rows.Cast<DataGridViewRow>()
                .Select(row => Convert.ToString(row.Cells["ProtocolCode"].Value))
                .SequenceEqual(new[] { "ncacn_ip_tcp", "ncacn_np" }),
            "restoring protocol order must keep the original order without scheduling a write");
        DragProtocol(protocols, 1, 0, columnName: "ProtocolSelected");
        Check(Convert.ToString(protocols.Rows[0].Cells["ProtocolCode"].Value) == "ncacn_ip_tcp",
            "checkbox interaction must never reorder protocols");
        DragProtocol(protocols, 1, 0);
        form.SetBusy(true);
        DragProtocol(protocols, 1, 0);
        Check(Convert.ToString(protocols.Rows[0].Cells["ProtocolCode"].Value) == "ncacn_np",
            "busy operation must prevent protocol dragging");
        form.SetBusy(false);
        form.ShowInspection(Snapshot());
        Check(Convert.ToString(protocols.Rows[0].Cells["ProtocolCode"].Value) == "ncacn_np",
            "inspection must preserve protocol order draft");
        var grid = Field<DataGridView>(form, "PermissionsGrid");
        var checkbox = grid.Rows[0].Cells["LocalAccess"];
        checkbox.Value = true;
        form.ShowInspection(Snapshot());
        Check(checkbox.Value is true, "inspection must preserve permission draft");
        form.SetBusy(true);
        Check(grid.ReadOnly || !grid.Enabled, "busy permission grid must not be editable");
        form.SetBusy(false);
        Check(!grid.ReadOnly && !checkbox.ReadOnly, "permissions must become editable after operation");
        ((IMainView)form).ConfigurationApplied(true);
        form.ShowInspection(Snapshot());
        Check(checkbox.Value is false, "successful apply must reload inspected values");
        checkbox.Value = true;
        checkbox.Value = false;
        Check(!Field<bool>(form, "_hasConfigurationDraft"), "restoring permissions must clear the draft marker");
        var authentication = Field<ComboBox>(form, "AuthenticationLevelComboBox");
        var originalAuthentication = authentication.SelectedIndex;
        var changedAuthentication = originalAuthentication == 1 ? 0 : 1;
        authentication.SelectedIndex = changedAuthentication;
        Check(Field<bool>(form, "_hasConfigurationDraft"), "changing authentication must create a draft");
        authentication.SelectedIndex = originalAuthentication;
        Check(!Field<bool>(form, "_hasConfigurationDraft"), "restoring authentication choice must clear the draft marker");
        checkbox.Value = true;
        authentication.SelectedIndex = changedAuthentication;
        checkbox.Value = false;
        Check(Field<bool>(form, "_hasConfigurationDraft"), "reverting one field must not clear other remaining changes");
        authentication.SelectedIndex = originalAuthentication;
        protocols.Rows[1].Cells["ProtocolSelected"].Value = false;
        Check(Field<bool>(form, "_hasConfigurationDraft"), "changing a protocol selection must create a draft");
        protocols.Rows[1].Cells["ProtocolSelected"].Value = true;
        Check(!Field<bool>(form, "_hasConfigurationDraft"), "restoring protocol enabled choices must clear the draft marker");

        form.SetCredentials(new LocalCredential("opcuser", "test-password"));
        WithoutModal(form, () => PumpUntil(() => Field<MainFormPresenter>(form, "_presenter").UserVerified,
            "automatic credential validation must complete without a dialog"));
        Check(Field<Button>(form, "TestConnectionButton").Enabled,
            "test entry must allow read-only preflight before configuration");
        form.SetBusy(true);
        Check(!Field<Button>(form, "TestConnectionButton").Enabled, "test cannot overlap busy operation");
        form.SetBusy(false);

        tabs.SelectedIndex = 2;
        foreach (var success in new[] { true, false })
        {
            WithoutModal(form, () => form.ShowProbeResult(new ConnectionProbeResult(success,
                ProbeStage.DcomActivation, TimeSpan.FromSeconds(2), "TEST-CODE", "test-result",
                ErrorConfidence.Confirmed, "test-suggestion")
            {
                NetworkChecks = [new("Ping", false, BackendText.B("Probe.PingNoReply", "TimedOut")),
                    new("TCP 5000", true, BackendText.B("Probe.PortOpen"))]
            }));
            var diagnosis = Field<RichTextBox>(form, "ConnectionLogTextBox").Text;
            var diagnostic = Field<string>(form, "_connectionDiagnosticText");
            Check(diagnosis.Contains("test-result") && diagnosis.Contains("test-suggestion")
                && diagnostic.Contains("TEST-CODE"), "actionable result must retain full diagnostics separately");
            Check(diagnostic.Contains("Ping") && diagnostic.Contains("TCP 5000"),
                "connection results must retain ping and the actual checked port on success and failure");
            Check(!Field<TextBox>(form, "OperationLogTextBox").Visible,
                "connection success or failure must not auto-expand logs");
        }
        WithoutModal(form, () =>
        {
            Func<CancellationToken, Task> operation = _ =>
            {
                form.ShowError(new OperationError("probe.input", "invalid", "test-input-error",
                    ErrorConfidence.Confirmed));
                return Task.CompletedTask;
            };
            var task = (Task)typeof(MainForm).GetMethod("RunAsync", PrivateInstance)!
                .Invoke(form, [operation, true])!;
            task.GetAwaiter().GetResult();
        });
        Check(Field<RichTextBox>(form, "ConnectionLogTextBox").Text.Contains("test-input-error"),
            "connection preflight errors must be visible inline");
        Check(Field<TextBox>(form, "OperationLogTextBox").Text.Contains("test-input-error"),
            "connection details must also be recorded in the bottom log");
        tabs.SelectedIndex = 1;
        ((IMainView)form).ConfigurationApplied(true);
        var boundaryCount = Math.Max(2, (protocols.ClientSize.Height - protocols.ColumnHeadersHeight) / 32 + 1);
        form.ShowInspection(Snapshot() with
        {
            DcomProtocols = Enumerable.Range(0, boundaryCount)
                .Select(index => new DcomProtocolState("nc_test_" + index, "协议 " + index, true)).ToArray()
        });
        var widthChanges = 0;
        protocols.ColumnWidthChanged += (_, _) => widthChanges++;
        DragProtocol(protocols, 1, 0);
        Check(widthChanges == 0, $"reordering at the scrollbar threshold must not resize header columns (events: {widthChanges})");
        var language = Field<Control>(form, "LanguageSelectorControl");
        var userInput = Field<TextBox>(form, "UserNameTextBox");
        userInput.Text = "opc-用户";
        var password = Field<TextBox>(form, "PasswordTextBox");
        password.Text = "Secret-123!";
        var permissions = Field<DataGridView>(form, "PermissionsGrid");
        permissions.Rows[0].Cells["LocalAccess"].Value = true;
        var protocolOrder = protocols.Rows.Cast<DataGridViewRow>().Select(row => row.Cells["ProtocolCode"].Value).ToArray();
        var auth = Field<ComboBox>(form, "AuthenticationLevelComboBox");
        auth.SelectedIndex = 2;
        var draftBeforeSwitch = Field<bool>(form, "_hasConfigurationDraft");
        var inspectionCalls = Inspector.CallCount;
        Field<TextBox>(form, "HostTextBox").Text = "OPC-主机";
        Field<Control>(form, "ProgIdTextBox").Text = "Vendor.Server.1";
        var portInput = Field<TextBox>(form, "PortTextBox");
        Check(portInput.Text == "135" && form.GetProbeRequest().Port == 135, "network check port must default to 135");
        portInput.Text = "0";
        try { form.GetProbeRequest(); Check(false, "port zero must be rejected before connecting"); }
        catch (ArgumentException) { }
        portInput.Text = "5000";
        Check(form.GetProbeRequest().Port == 5000, "connection request must use the entered port");
        form.SetLocalizedOperationStage(() => UiText.Get("App.MainForm_Workflow.PreparingOperation"));
        Field<TextBox>(form, "ClsidTextBox").Text = "invalid";
        try { form.GetProbeRequest(); Check(false, "invalid CLSID must be rejected"); }
        catch (ArgumentException exception)
        {
            Check(new TextLocalizer().Render(BackendText.FromException(exception), CultureInfo.GetCultureInfo("en-US"))
                .Contains("CLSID") && BackendText.FromException(exception).Key is not null,
                "app-generated input errors must retain resource metadata for later switching");
        }
        var logBeforeSwitch = Field<TextBox>(form, "OperationLogTextBox").Text;
        SelectLanguage(language, "en-US");
        Application.DoEvents();
        Check(UiText.Culture.Name == "en-US" && File.ReadAllText(logPreferencePath + ".language") == "en-US", "language must switch immediately and persist");
        Check(userInput.Text == "opc-用户" && password.Text == "Secret-123!", "language switch must preserve credentials verbatim");
        Check(Inspector.CallCount == inspectionCalls, "language switch must not run another inspection");
        Check(Field<TextBox>(form, "HostTextBox").Text == "OPC-主机"
            && Field<Control>(form, "ProgIdTextBox").Text == "Vendor.Server.1"
            && Field<TextBox>(form, "ClsidTextBox").Text == "invalid"
            && portInput.Text == "5000", "language switch must preserve connection inputs");
        Check(Field<Func<string>>(form, "_operationStage")() == UiText.Get("App.MainForm_Workflow.PreparingOperation"),
            "future wait logs must render their stage in the current language");
        Check(Convert.ToString(Field<DataGridView>(form, "InspectionGrid").Rows[0].Cells["InspectionName"].Value) == "OPC DA runtime check",
            "existing structured inspection results must rerender without rescanning");
        Check(tabs.SelectedIndex == 1 && auth.SelectedIndex == 2, "language switch must preserve selected page and authentication setting");
        Check(Equals(permissions.Rows[0].Cells["LocalAccess"].Value, true), "language switch must preserve permission draft");
        Check(protocolOrder.SequenceEqual(protocols.Rows.Cast<DataGridViewRow>().Select(row => row.Cells["ProtocolCode"].Value)), "language switch must preserve protocol order");
        Check(protocols.Rows.Cast<DataGridViewRow>().All(row =>
                Equals(row.Cells["ProtocolDescription"].Value, UiText.Get("App.Protocol.CommunicationDescription"))),
            "protocol descriptions must switch language with the rest of the configuration table");
        var stepBadges = Descendants(tabs.TabPages[1]).Where(control => control.GetType().Name == "StepBadge").ToArray();
        Check(stepBadges.Length == 5 && stepBadges.All(badge => badge.Parent!.Controls.OfType<Label>()
                .Where(label => label.Font.Bold).Any(title => title.Left > badge.Right)),
            "localized step titles must remain aligned to the right of their numbered badges");
        Check(Field<bool>(form, "_hasConfigurationDraft") == draftBeforeSwitch, "language switch must not change dirty-state tracking");
        Check(Field<TextBox>(form, "OperationLogTextBox").Text == logBeforeSwitch,
            "language switch must not duplicate or rewrite historical logs");
        Check(!Field<Button>(form, "TestConnectionButton").Text.Any(character => character >= '\u4e00' && character <= '\u9fff'), "English action labels must not contain Chinese");
        Check(Field<ToolTip>(form, "_logHelpToolTip").GetToolTip(helpTarget!)!.Contains("Live"), "help tooltip must switch language");
        foreach (var size in new[] { form.Size, form.MinimumSize })
        {
            var previousSize = form.Size;
            form.Size = size;
            tabs.SelectedIndex = 1;
            Application.DoEvents();
            foreach (var button in new[] { Field<Button>(form, "ConfigureButton") })
                Check(button.Right <= button.Parent!.ClientSize.Width, "translated configuration action must stay inside its panel");
            Check(protocols.Height > protocols.ColumnHeadersHeight, "translated section captions must leave protocol content visible");
            foreach (DataGridViewColumn column in permissions.Columns)
            {
                if (!column.Visible) continue;
                var words = column.HeaderText.Split(' ');
                Check(words.All(word => TextRenderer.MeasureText(word, permissions.ColumnHeadersDefaultCellStyle.Font ?? permissions.Font).Width + 12 <= column.Width),
                    "permission header words must fit without horizontal clipping: " + column.Name);
            }
            form.Size = previousSize;
        }
        using (var reopenedLanguage = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(),
            languagePreferencePath: logPreferencePath + ".language", initialUiCulture: CultureInfo.GetCultureInfo("zh-CN")))
            Check(Field<Control>(reopenedLanguage, "LanguageSelectorControl").Text == "English",
                "reopening must prefer saved English over Chinese system language");
        if (args.Length > 0)
        {
            foreach (var page in new[] { 0, 1, 2 })
            {
                tabs.SelectedIndex = page;
                form.Refresh();
                Application.DoEvents();
                using var screenshot = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(screenshot, new Rectangle(Point.Empty, form.Size));
                screenshot.Save(Path.Combine(args[0], $"english-page-{page}.png"));
            }
        }
        SelectLanguage(language, "zh-CN");
        Application.DoEvents();
        CheckGridContentPriority();
        CheckInspectionHeaderStability();
        form.Hide(); // Separate close tests below use isolated preference files.
        CheckCloseWorkflow("exit");
        CheckCloseWorkflow("cancel");
        CheckCloseWorkflow("minimize");
        CheckCloseWorkflow("exit", "Exit", revert: true);
        CheckCloseWorkflow("cancel", "Exit");
        CheckCloseWorkflow("minimize", "MinimizeToTray");
        CheckCloseRememberLayout(args.FirstOrDefault());
        foreach (var failure in Failures) Console.Error.WriteLine("FAIL: " + failure);
        if (Failures.Count == 0) Console.WriteLine("PASS: workflow UI regressions");
        return Failures.Count == 0 ? 0 : 1;
    }

    private static void CheckConfigurationPreviewEntry()
    {
        using var form = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector());
        UiText.Select("zh-CN");
        form.Show();
        Field<TabControl>(form, "MainTabs").SelectedIndex = 1;
        var preview = Field<Button>(form, "PreviewConfigurationButton");
        var apply = Field<Button>(form, "ConfigureButton");
        Check(preview.Text == "预览变更", "configuration preview entry must be localized in Chinese");
        Check(preview.Parent == apply.Parent, "preview and apply actions must share the change-plan action area");
        form.ShowPlan(new ConfigurationPlan(Guid.NewGuid(), DateTimeOffset.UtcNow, null!, null!,
            [new PlannedChange("DLL", "OPC Automation", "需要修复", false)]));
        var planText = Field<TextBoxBase>(form, "ConfigurationPlanTextBox");
        Check(planText.Text.Contains("主动选择", StringComparison.Ordinal)
            && planText.Text.Contains("环境修复", StringComparison.Ordinal)
            && planText.Text.Contains("OPC Automation", StringComparison.Ordinal),
            "preview must distinguish selected edits from optional environment repairs");
        form.ShowInspection(Snapshot());
        Check(form.GetSelectedPermissions().Count == 0,
            "unchanged inspected permissions must not be submitted as DCOM edits");
        var permission = Field<DataGridView>(form, "PermissionsGrid").Rows[0].Cells["LocalAccess"];
        permission.Value = true;
        var selectedPermissions = form.GetSelectedPermissions();
        Check(selectedPermissions.Count == 1
            && selectedPermissions[0].Rights.HasFlag(DcomRights.ExecuteLocal),
            "an edited permission must be included in the DCOM plan");
        permission.Value = false;
        Check(form.GetSelectedPermissions().Count == 0,
            "restoring the inspected permission must clear the DCOM plan selection");
        form.ShowInspection(Snapshot() with
        {
            DcomConfigurationPermissions = [new(DcomPermissionArea.Access, DcomPermissionScope.Restriction,
                "Administrators", SidValue.Parse("S-1-5-32-544"), DcomPermissionOrigin.Explicit,
                DcomRights.ExecuteLocal, DcomRights.ExecuteLocal, DcomRights.ExecuteLocal,
                DcomPermissionApplicationState.Configured)]
        });
        Check(form.GetSelectedPermissions().Count == 0,
            "an unchanged existing permission must not be submitted for reconciliation");
        permission.Value = false;
        selectedPermissions = form.GetSelectedPermissions();
        Check(selectedPermissions.Count == 1
            && selectedPermissions[0].Rights == DcomRights.None
            && selectedPermissions[0].ReplaceExisting,
            "removing an existing permission must remain an explicit DCOM edit");
        permission.Value = true;
        Check(form.GetSelectedPermissions().Count == 0,
            "restoring an existing permission must remove its planned edit");
        form.ShowInspection(Snapshot() with { DcomProtocols = [], Items = [
            new("DCOM", BackendText.B("Dcom.Protocols"), BackendText.B("State.NotConfigured"),
                InspectionStatus.Failed, BackendText.B("Dcom.ProtocolsRequired"))] });
        var repair = Field<DataGridView>(form, "EnvironmentRepairGrid").Rows[0].Cells[0];
        Check(repair.Value is false && form.GetBasicConfigurationRequest().Protocols is null,
            "inspection fallback must not silently schedule default-protocol writes");
        repair.Value = true;
        Check(form.GetBasicConfigurationRequest().Protocols?.SequenceEqual(["ncacn_ip_tcp"]) == true,
            "opting into protocol repair must include the default protocol fallback");
        repair.Value = false;
        Check(form.GetBasicConfigurationRequest().Protocols is null,
            "turning off protocol repair must clear the fallback plan");

        UiText.Select("en-US");
        Application.DoEvents();
        Check(preview.Text == "Preview changes", "configuration preview entry must follow the selected language");
        Check(preview.Top == apply.Top, "configuration preview and apply actions must appear on the same row");
        Check(preview.Left < apply.Left, "configuration preview entry must appear to the left of the apply action");
        var actionArea = preview.Parent!;
        Check(Math.Abs(preview.Width - apply.Width) <= 1,
            "configuration preview and apply actions must have equal visual weight");
        Check(preview.Left <= 4 && apply.Right >= actionArea.ClientSize.Width - 4,
            "configuration actions must use the available row width");
        Check(preview.Right <= actionArea.ClientSize.Width && apply.Right <= actionArea.ClientSize.Width,
            "configuration actions must fit inside their action area");
        Check(preview.Bottom <= actionArea.ClientSize.Height && apply.Bottom <= actionArea.ClientSize.Height,
            "configuration actions must fit vertically inside their action area");
        var headerApply = Descendants(form).Single(control => control.Name == "ApplyConfigurationHeaderButton");
        var configurationPage = Field<TabControl>(form, "MainTabs").SelectedTab!;
        Check(configurationPage.RectangleToScreen(configurationPage.ClientRectangle).Right
              - headerApply.RectangleToScreen(headerApply.ClientRectangle).Right <= 16,
            "configuration header must align to the right edge of the workspace");
        var planSection = Descendants(form).Single(control => control.Name == "ConfigurationPlanSection");
        var confirmationIcon = Descendants(form).Single(control => control.Name == "ConfigurationConfirmationIcon");
        Check(planSection.RectangleToScreen(planSection.ClientRectangle)
                .Contains(confirmationIcon.RectangleToScreen(confirmationIcon.ClientRectangle)),
            "the change-panel confirmation icon must stay fully inside its card");
        UiText.Select("zh-CN");
    }

    private static T Field<T>(object target, string name)
    {
        for (var type = target.GetType(); type is not null; type = type.BaseType)
        {
            var field = type.GetField(name, PrivateInstance | BindingFlags.DeclaredOnly);
            if (field is not null) return (T)field.GetValue(target)!;
        }

        throw new MissingFieldException(target.GetType().FullName, name);
    }

    private static void CheckCloseRememberLayout(string? screenshotDirectory)
    {
        var previousCulture = UiText.Culture.Name;
        var type = typeof(MainForm).Assembly.GetType("DComEasy.App.CloseChoiceDialog")!;
        foreach (var language in new[] { "zh-CN", "en-US" })
        foreach (var state in new[] { "normal", "draft", "busy" })
        {
            UiText.Select(language);
            using var dialog = (Form)Activator.CreateInstance(type, PrivateInstance, null, [state == "busy", state == "draft"], null)!;
            dialog.Show();
            Application.DoEvents();
            var remember = Descendants(dialog).OfType<CheckBox>().Single();
            var body = remember.Parent!.Controls.OfType<Label>().Single();
            if (state == "normal")
                Check(!body.Text.Contains('\n'), $"{language}: the idle close prompt should only explain tray recovery");
            var bodyHeight = TextRenderer.MeasureText(body.Text, body.Font, new Size(body.Width, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height;
            var gap = (remember.PointToScreen(Point.Empty).Y - body.PointToScreen(Point.Empty).Y - bodyHeight) * 96d / dialog.DeviceDpi;
            Check(gap >= 6 && gap <= 14, $"{language}/{state}: remember option must closely follow rendered body (gap {gap:F1})");
            Check(remember.Text == (language == "zh-CN" ? "记住我的选择" : "Remember my choice"), "remember label must omit the permanent reset explanation");
            Check(remember.ForeColor != Color.White && remember.Font.Bold,
                "remember option must use readable bold secondary styling");
            Check(remember.Height * 96d / dialog.DeviceDpi >= 24, "remember option must retain a usable click target");
            Check(remember.PointToScreen(Point.Empty).X == body.PointToScreen(Point.Empty).X, "remember option and body must align left");
            Check(!remember.Checked, "layout changes must not preselect remembering");
            remember.Checked = true;
            Check((bool)type.GetProperty("Remember", PrivateInstance)!.GetValue(dialog)!, "checkbox must still control remember behavior");
            remember.Checked = false;
            if (type.GetField("_rememberToolTip", PrivateInstance)?.GetValue(dialog) is ToolTip tip)
                Check(!string.IsNullOrWhiteSpace(tip.GetToolTip(remember)) && tip.OwnerDraw, "reset explanation must use a themed hover tooltip");
            else Check(false, "reset explanation must remain available on hover");
            if (screenshotDirectory is not null)
            {
                using var screenshot = new Bitmap(dialog.Width, dialog.Height);
                dialog.DrawToBitmap(screenshot, dialog.ClientRectangle);
                screenshot.Save(Path.Combine(screenshotDirectory, $"close-{language}-{state}.png"));
            }
            dialog.Hide();
        }
        UiText.Select(previousCulture);
    }

    private static void CheckInspectionHeaderStability()
    {
        using var window = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(),
            languagePreferencePath: Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".language"), initialUiCulture: CultureInfo.GetCultureInfo("zh-CN"));
        window.Show();
        Application.DoEvents();
        Field<Button>(window, "CheckButton").PerformClick();
        WaitForInspection(window);
        var basic = Snapshot();
        var dense = basic with
        {
            Items = Enumerable.Repeat(basic.Items[0], 30).ToArray(),
            DcomRolePermissions = Enumerable.Repeat(basic.DcomConfigurationPermissions[0], 30).ToArray(),
            DcomProtocols = Enumerable.Range(0, 20).Select(index => new DcomProtocolState("protocol_" + index, "Protocol " + index, true)).ToArray()
        };
        window.ShowInspection(dense);
        Application.DoEvents();
        foreach (var name in new[] { "InspectionGrid", "DcomRolePermissionsGrid", "PermissionsGrid", "ProtocolsGrid" })
        {
            var grid = Field<DataGridView>(window, name);
            Field<TabControl>(window, "MainTabs").SelectedIndex = name is "InspectionGrid" or "DcomRolePermissionsGrid" ? 0 : 1;
            Application.DoEvents();
            var before = grid.Columns.Cast<DataGridViewColumn>().Select(column => column.Width).ToArray();
            var origin = grid.PointToScreen(Point.Empty);
            var changes = 0;
            DataGridViewColumnEventHandler handler = (_, _) => changes++;
            grid.ColumnWidthChanged += handler;
            window.SetBusy(true);
            window.ShowInspection(dense);
            window.SetBusy(false);
            Application.DoEvents();
            Check(changes == 0, name + " must not resize headers during repeated inspection (events: " + changes + ")");
            Check(before.SequenceEqual(grid.Columns.Cast<DataGridViewColumn>().Select(column => column.Width)), name + " repeated check must retain column widths");
            Check(origin == grid.PointToScreen(Point.Empty), name + " repeated check must retain table origin");
            window.ShowInspection(basic);
            Application.DoEvents();
            Check(before.SequenceEqual(grid.Columns.Cast<DataGridViewColumn>().Select(column => column.Width)), name + " scrollbar disappearance must not shift headers");
            grid.ColumnWidthChanged -= handler;
            window.ShowInspection(dense);
        }
        SelectLanguage(Field<Control>(window, "LanguageSelectorControl"), "en-US");
        Field<TabControl>(window, "MainTabs").SelectedIndex = 0;
        Application.DoEvents();
        var scrolled = Field<DataGridView>(window, "DcomRolePermissionsGrid");
        scrolled.HorizontalScrollingOffset = 30;
        scrolled.FirstDisplayedScrollingRowIndex = 4;
        var scrollBefore = scrolled.HorizontalScrollingOffset;
        var firstRowBefore = scrolled.FirstDisplayedScrollingRowIndex;
        window.ShowInspection(dense);
        Application.DoEvents();
        Check(scrolled.HorizontalScrollingOffset == scrollBefore, "checking again must retain horizontal header position after scrolling");
        Check(scrolled.FirstDisplayedScrollingRowIndex == firstRowBefore, "checking again must retain the current result scroll position");
        window.Hide();
    }

    private static void SelectLanguage(Control selector, string code)
    {
        var menu = Field<ContextMenuStrip>(selector, "_menu");
        var item = menu.Items.OfType<ToolStripMenuItem>()
            .Single(entry => ((SupportedLanguage)entry.Tag!).Code == code);
        item.PerformClick();
        Application.DoEvents();
    }

    private static void ClickControl(Control control)
    {
        if (IsIsolatedDesktop())
        {
            // The interactive desktop owns the mouse. Dispatch to this control only.
            typeof(Control).GetMethod("OnClick", PrivateInstance)!.Invoke(control, [EventArgs.Empty]);
            Application.DoEvents();
            return;
        }
        var point = control.PointToScreen(new Point(control.Width / 2, control.Height / 2));
        SetCursorPos(point.X, point.Y);
        MouseEvent(0x0002, 0, 0, 0, UIntPtr.Zero);
        MouseEvent(0x0004, 0, 0, 0, UIntPtr.Zero);
        Application.DoEvents();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "mouse_event")]
    private static extern void MouseEvent(uint flags, uint x, uint y, uint data, UIntPtr extraInfo);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);
    private static void CheckCloseWorkflow(string action, string? saved = null, bool revert = false)
    {
        var preferencePath = Path.Combine(Path.GetTempPath(), "DComEasy.CloseTests-" + Guid.NewGuid(), "close.txt");
        if (saved is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(preferencePath)!);
            File.WriteAllText(preferencePath, saved);
        }
        using var window = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(),
            languagePreferencePath: preferencePath + ".language", initialUiCulture: CultureInfo.GetCultureInfo("zh-CN"));
        var preferenceType = typeof(MainForm).Assembly.GetType("DComEasy.App.ClosePreference")!;
        var preference = Activator.CreateInstance(preferenceType, PrivateInstance, null, [preferencePath], null);
        typeof(MainForm).GetField("_closePreference", PrivateInstance)!.SetValue(window, preference);
        window.Show();
        Application.DoEvents();
        Field<Button>(window, "CheckButton").PerformClick();
        WaitForInspection(window);
        Field<DataGridView>(window, "PermissionsGrid").Rows[0].Cells["LocalAccess"].Value = true;
        if (revert) Field<DataGridView>(window, "PermissionsGrid").Rows[0].Cells["LocalAccess"].Value = false;
        var count = 0;
        using var timer = new System.Windows.Forms.Timer { Interval = 30 };
        timer.Tick += (_, _) =>
        {
            foreach (var dialog in window.OwnedForms.Where(item => item.Modal).ToArray())
            {
                count++;
                if (count > 1) { dialog.Close(); continue; }
                Check(Descendants(dialog).OfType<Label>().Any(label => label.Text.Contains("不会撤销")),
                    "one close dialog must explain that exiting discards choices, not applied settings");
                Descendants(dialog).OfType<CheckBox>().Single().Checked = true;
                if (action == "cancel") { dialog.Close(); continue; }
                Descendants(dialog).OfType<Button>().Single(button => action == "exit"
                    ? button.Text.Contains("退出") : button.Text.Contains("最小化")).PerformClick();
            }
        };
        timer.Start();
        window.Close();
        timer.Stop();
        var expectedDialogs = saved == "MinimizeToTray" || (saved == "Exit" && revert) ? 0 : 1;
        Check(count == expectedDialogs, "close prompts must respect actual differences and saved behavior");
        if (action == "exit")
        {
            Check(window.IsDisposed, "confirmed exit must close the window without a second confirmation");
            Check(File.Exists(preferencePath) && File.ReadAllText(preferencePath) == "Exit", "confirmed exit must save its preference");
        }
        else if (action == "cancel")
        {
            Check(window.Visible && !window.IsDisposed, "cancel must keep the window open");
            Check(saved is null ? !File.Exists(preferencePath) : File.ReadAllText(preferencePath) == saved,
                "cancel must not save a checked remember preference");
        }
        else
        {
            Check(!window.Visible && !window.IsDisposed && Field<bool>(window, "_hasConfigurationDraft"),
                "minimizing must preserve the draft without exiting");
            Check(File.Exists(preferencePath) && File.ReadAllText(preferencePath) == "MinimizeToTray", "confirmed minimize must save its preference");
        }
        if (!window.IsDisposed) window.Hide();
    }
    private static void DragProtocol(DataGridView grid, int source, int target, bool after = false,
        string columnName = "ProtocolName", Action? duringDrag = null)
    {
        var column = grid.Columns[columnName]!.Index;
        var start = grid.GetCellDisplayRectangle(column, source, true);
        var end = grid.GetCellDisplayRectangle(column, target, true);
        typeof(Control).GetMethod("OnMouseDown", PrivateInstance)!.Invoke(grid,
            [new MouseEventArgs(MouseButtons.Left, 1, start.Left + 20, start.Top + start.Height / 2, 0)]);
        var targetY = after ? end.Bottom - 2 : end.Top + 2;
        typeof(Control).GetMethod("OnMouseMove", PrivateInstance)!.Invoke(grid,
            [new MouseEventArgs(MouseButtons.Left, 0, end.Left + 20, targetY, 0)]);
        duringDrag?.Invoke();
        typeof(Control).GetMethod("OnMouseUp", PrivateInstance)!.Invoke(grid,
            [new MouseEventArgs(MouseButtons.Left, 1, end.Left + 20, targetY, 0)]);
    }
    private static IEnumerable<Control> Descendants(Control parent) => parent.Controls.Cast<Control>()
        .SelectMany(child => new[] { child }.Concat(Descendants(child)));
    private static void WithoutModal(Form owner, Action action)
    {
        var modalCount = 0;
        using var timer = new System.Windows.Forms.Timer { Interval = 30 };
        timer.Tick += (_, _) =>
        {
            foreach (var dialog in owner.OwnedForms.Where(window => window.Modal).ToArray())
            {
                modalCount++;
                dialog.Close();
            }
        };
        timer.Start();
        action();
        Check(modalCount == 0, "connection result/error must not open a modal dialog");
    }
    private static void CheckApplicationIcon(MainForm form, string? publishedExe = null)
    {
        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("DComEasy.App.AppIcon.ico");
        Check(stream is not null, "application must embed its dedicated icon instead of using the Windows default");
        if (stream is null) return;
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        Check(reader.ReadUInt16() == 0 && reader.ReadUInt16() == 1, "application icon must be a valid ICO");
        var count = reader.ReadUInt16();
        var sizes = new HashSet<int>();
        var accent = (Color)typeof(MainForm).Assembly.GetType("DComEasy.App.UiTheme")!
            .GetField("Accent", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        for (var i = 0; i < count; i++)
        {
            var width = reader.ReadByte();
            var height = reader.ReadByte();
            Check(width == height, "icon frames must remain square");
            sizes.Add(width == 0 ? 256 : width);
            stream.Position += 6;
            var length = reader.ReadUInt32();
            var offset = reader.ReadUInt32();
            var nextEntry = stream.Position;
            stream.Position = offset;
            using var frameStream = new MemoryStream(reader.ReadBytes(checked((int)length)));
            using var frame = new Bitmap(frameStream);
            var solidColors = new Dictionary<int, int>();
            var visibleSymbolPixels = 0;
            for (var y = 0; y < frame.Height; y++)
            for (var x = 0; x < frame.Width; x++)
            {
                var pixel = frame.GetPixel(x, y);
                if (pixel.A < 240) continue;
                solidColors[pixel.ToArgb()] = solidColors.GetValueOrDefault(pixel.ToArgb()) + 1;
                if (Luminance(pixel) > Luminance(accent) && Contrast(pixel, accent) >= 3) visibleSymbolPixels++;
            }
            var dominant = Color.FromArgb(solidColors.OrderByDescending(pair => pair.Value).First().Key);
            Check(Math.Abs(dominant.R - accent.R) <= 8 && Math.Abs(dominant.G - accent.G) <= 8
                && Math.Abs(dominant.B - accent.B) <= 8,
                $"{frame.Width}px icon must share the application accent, including its small native frames");
            Check(visibleSymbolPixels > frame.Width * frame.Height / 20,
                $"{frame.Width}px icon must retain a contrasting symbol after downsampling");
            Check(frame.GetPixel(0, 0).A == 0 && frame.GetPixel(frame.Width - 1, frame.Height - 1).A == 0,
                $"{frame.Width}px icon must keep transparent outer corners");
            stream.Position = nextEntry;
        }
        Check(new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 }.All(sizes.Contains),
            "icon must provide native small, high-DPI and Explorer sizes");
        stream.Position = 0;
        using var source = new Icon(stream, 32, 32);
        using var splash = (Form)Activator.CreateInstance(typeof(MainForm).Assembly.GetType("DComEasy.App.StartupSplash")!, true)!;
        var trayIcon = Field<NotifyIcon>(form, "_trayIcon").Icon;
        using var exeIcon = Icon.ExtractAssociatedIcon(Path.Combine(AppContext.BaseDirectory, "DComEasy.exe"));
        // Read the actual published apphost as well, not just the test build's
        // EXE: an older publish folder can otherwise silently retain old artwork.
        using var publishedIcon = publishedExe is null ? null : Icon.ExtractAssociatedIcon(publishedExe);
        var targets = new List<(string Name, Icon? Icon)>
            { ("window", form.Icon), ("tray", trayIcon), ("EXE", exeIcon), ("startup", splash.Icon) };
        if (publishedExe is not null) targets.Add(("published EXE", publishedIcon));
        foreach (var (name, icon) in targets)
        {
            Check(icon is not null, name + " must have an application icon");
            if (icon is null) continue;
            var requiredSize = name == "tray" ? SystemInformation.SmallIconSize
                : name == "startup" ? new Size(64, 64) : new Size(32, 32);
            using var expected = new Icon(source, requiredSize);
            using var expectedBitmap = expected.ToBitmap();
            using var actual = icon.ToBitmap();
            Check(actual.Size == expectedBitmap.Size, name + " must use its native display size");
            if (actual.Size != expectedBitmap.Size) continue;
            var matches = true;
            for (var y = 0; y < actual.Height; y++)
            for (var x = 0; x < actual.Width; x++)
                if (actual.GetPixel(x, y) != expectedBitmap.GetPixel(x, y)) matches = false;
            Check(matches, name + " must render the branded icon without falling back to a system icon");
        }
    }

    private static void Check(bool condition, string message) { if (!condition) Failures.Add(message); }
    private static MachineInspectionSnapshot Snapshot() => new(DateTimeOffset.Now,
        [new("OPCEnum", BackendText.B("Opc.Check"), BackendText.B("State.Running"), InspectionStatus.Passed, null)])
    {
        DcomProtocols = [new("ncacn_ip_tcp", "面向连接的 TCP/IP", true), new("ncacn_np", "命名管道", true)],
        DcomConfigurationPermissions = [new(DcomPermissionArea.Access, DcomPermissionScope.Restriction,
            "Administrators", SidValue.Parse("S-1-5-32-544"), DcomPermissionOrigin.Explicit,
            DcomRights.None, DcomRights.ExecuteLocal, DcomRights.None, DcomPermissionApplicationState.NotConfigured)]
    };
    private sealed class Inspector : IMachineInspector
    {
        internal static int CallCount;
        public Task<OperationResult<MachineInspectionSnapshot>> InspectAsync(string? name, CancellationToken token)
        {
            Interlocked.Increment(ref CallCount);
            return Task.FromResult(OperationResult<MachineInspectionSnapshot>.Success(Snapshot()));
        }
    }
    private sealed class NeverWrite : IConfigurationCoordinator
    {
        public Task<OperationResult<LocalUserCheck>> EnsureUserAsync(LocalCredential c, bool create, CancellationToken t)
        {
            if (create) throw new InvalidOperationException("UI test must not create users");
            return Task.FromResult(OperationResult<LocalUserCheck>.Success(new(c.UserName,
                SidValue.Parse("S-1-5-21-1-2-3-1001"), LocalUserState.Enabled, true)));
        }
        public Task<OperationResult<ConfigurationPlan>> PlanAsync(ConfigurationRequest r, CancellationToken t) => throw new InvalidOperationException("UI test must not plan writes");
        public Task<OperationResult<ConfigurationRunResult>> ExecuteAsync(Guid id, ConfigurationRequest r, CancellationToken t) => throw new InvalidOperationException("UI test must not write machine configuration");
    }
    private sealed class NeverProbe : IConnectionProbeLauncher
    {
        public Task<OperationResult<ConnectionProbeResult>> RunAsync(LocalCredential c, SidValue s, ConnectionProbeRequest r, CancellationToken t) => throw new InvalidOperationException("UI test must not connect to a server");
    }
}
