using System.Globalization;
using System.Reflection;
using DComEasy.App;
using DComEasy.Core.Localization;
using DComEasy.Core.Environment;

internal static partial class Program
{
    // Catches dark native chrome, white-on-light text, and status/action color
    // coupling in actual controls, including owner-drawn interaction states.
    private static void CheckLightTheme(string? screenshots = null)
    {
        CheckInputBorderSymmetry();
        CheckButtonBorderSymmetry();
        CheckInputFocusBorder(screenshots);
        var assembly = typeof(MainForm).Assembly;
        var theme = assembly.GetType("DComEasy.App.UiTheme")!;
        Color Token(string name) => (Color)theme.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        var designTokens = new Dictionary<string, Color>
        {
            ["Window"] = Color.FromArgb(239, 245, 255),
            ["Surface"] = Color.White,
            ["Border"] = Color.FromArgb(207, 223, 249),
            ["BorderStrong"] = Color.FromArgb(174, 194, 226),
            ["ButtonBorder"] = Color.FromArgb(182, 202, 234),
            ["Text"] = Color.FromArgb(15, 29, 55),
            ["MutedText"] = Color.FromArgb(61, 82, 118),
            ["FaintText"] = Color.FromArgb(91, 112, 145),
            ["Accent"] = Color.FromArgb(12, 102, 245),
            ["NavigationSelected"] = Color.FromArgb(248, 251, 255),
            ["Success"] = Color.FromArgb(12, 153, 75),
            ["SuccessSurface"] = Color.FromArgb(230, 248, 238),
            ["Amber"] = Color.FromArgb(205, 106, 0),
            ["AmberDark"] = Color.FromArgb(255, 244, 223),
            ["Red"] = Color.FromArgb(217, 45, 32),
            ["RedDark"] = Color.FromArgb(253, 236, 236),
            ["Selection"] = Color.FromArgb(219, 235, 255)
        };
        foreach (var token in designTokens)
            Check(Token(token.Key) == token.Value,
                $"theme token {token.Key} must match the approved design value {token.Value} (actual={Token(token.Key)})");
        foreach (var name in new[] { "Window", "Sidebar", "Surface", "SurfaceRaised", "Input" })
            Check(Luminance(Token(name)) > .75, name + " must use a light surface");
        foreach (var background in new[] { "Window", "Sidebar", "Surface", "SurfaceRaised", "Input", "Disabled", "Selection" })
        foreach (var foreground in new[] { "Text", "MutedText", "FaintText" })
            Readable(Token(foreground), Token(background), foreground + " on " + background);
        Check(Contrast(Token("BorderStrong"), Token("Input")) >= 1.5,
            "input outlines must remain distinguishable from their light surface");

        foreach (var kind in new[] { "Primary", "DialogPrimary", "DialogClose", "Secondary", "Destructive", "Input", "Export" })
        {
            var type = assembly.GetType("DComEasy.App.ThemedButton")!;
            using var button = (Button)Activator.CreateInstance(type, true)!;
            var property = type.GetProperty("Kind", PrivateInstance)!;
            property.SetValue(button, Enum.Parse(property.PropertyType, kind));
            foreach (var state in new[] { "normal", "hover", "pressed", "disabled" })
            {
                if (state == "hover") typeof(Control).GetMethod("OnMouseEnter", PrivateInstance)!.Invoke(button, [EventArgs.Empty]);
                if (state == "pressed") typeof(Control).GetMethod("OnMouseDown", PrivateInstance)!.Invoke(button, [new MouseEventArgs(MouseButtons.Left, 1, 8, 8, 0)]);
                if (state == "disabled") button.Enabled = false;
                var foreground = (Color)type.GetProperty("EffectiveForegroundColor", PrivateInstance)!.GetValue(button)!;
                var background = (Color)type.GetProperty("EffectiveBackgroundColor", PrivateInstance)!.GetValue(button)!;
                Readable(foreground, background, kind + " " + state);
                if (state != "disabled" && kind is "Primary" or "DialogPrimary")
                    Check(foreground == Color.White, kind + " must retain white text on its accent surface");
                if (state != "disabled" && kind == "DialogClose")
                    Check(Luminance(background) > .8 && foreground != Color.White,
                        "dialog close control must use a dark icon on the light title bar");
            }
        }

        var previous = UiText.Culture;
        try
        {
            foreach (var language in new[] { "zh-CN", "en-US" })
            {
                UiText.Select(language);
                using var form = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(),
                    languagePreferencePath: Path.Combine(Path.GetTempPath(), "DComEasy.LightTheme", Guid.NewGuid() + ".language"),
                    initialUiCulture: CultureInfo.GetCultureInfo(language));
                form.Show();
                Field<Button>(form, "CheckButton").PerformClick();
                WaitForInspection(form);
                Check(UiText.Culture.Name.Equals(language, StringComparison.OrdinalIgnoreCase),
                    "theme checks must use the requested language without inheriting desktop preferences");
                if (DwmGetWindowAttribute(form.Handle, 20, out var dark, sizeof(int)) == 0)
                    Check(dark == 0, "native title bar must not force dark mode");
                if (DwmGetWindowAttribute(form.Handle, 35, out var caption, sizeof(int)) == 0
                    && DwmGetWindowAttribute(form.Handle, 36, out var captionText, sizeof(int)) == 0)
                    Readable(ColorTranslator.FromWin32(captionText), ColorTranslator.FromWin32(caption), "native title bar");
                form.ShowInspection(Snapshot() with
                {
                    Items = Enum.GetValues<InspectionStatus>().Select(status =>
                        new InspectionItem("DCOM", status.ToString(), "diagnostic value", status, null)).ToArray()
                });
                var inspection = Field<DataGridView>(form, "InspectionGrid");
                DataGridViewCellStyle StatusStyle(InspectionStatus status) => inspection.Rows.Cast<DataGridViewRow>()
                    .Single(row => Equals(row.Cells["InspectionName"].Value, status.ToString()))
                    .Cells["InspectionStatus"].InheritedStyle.Clone();
                var information = StatusStyle(InspectionStatus.Information);
                var passed = StatusStyle(InspectionStatus.Passed);
                var warning = StatusStyle(InspectionStatus.Warning);
                var failed = StatusStyle(InspectionStatus.Failed);
                Check(information.ForeColor.B > information.ForeColor.R
                      && information.ForeColor.B > information.ForeColor.G,
                    "information diagnosis must use the blue information accent");
                Check(passed.ForeColor.G > passed.ForeColor.R && passed.ForeColor.G > passed.ForeColor.B,
                    "passed diagnosis must stay green, not use the blue action accent");
                Check(warning.ForeColor.R > warning.ForeColor.G && warning.ForeColor.G > warning.ForeColor.B,
                    "warning diagnosis must retain an amber foreground");
                Check(failed.ForeColor.R > failed.ForeColor.G * 2 && failed.ForeColor.R > failed.ForeColor.B * 2,
                    "failed diagnosis must retain a red foreground");
                form.ShowInspection(DesignReferenceSnapshot(language));
                form.Size = new Size(1488, 1058);
                Application.DoEvents();
                SaveThemeScreenshot(form, screenshots, language + "-design-1488x1058");
                form.Size = new Size(1672, 941);
                Application.DoEvents();
                var roleGrid = Descendants(form).OfType<DataGridView>()
                    .Single(grid => grid.Name == "DcomRolePermissionsGrid");
                Check(roleGrid.Visible && roleGrid.Height > roleGrid.ColumnHeadersHeight,
                    "role permissions must remain directly visible in the diagnosis workspace");
                if (language == "en-US")
                {
                    foreach (var conclusionCaption in new[] { "Healthy", "Read / info", "Review", "Required" })
                    {
                        Check(Descendants(form).OfType<Control>().Any(control => control.Text == conclusionCaption),
                            $"diagnostic conclusion must show the '{conclusionCaption}' metric");
                    }
                }
                var tabs = Field<TabControl>(form, "MainTabs");
                for (var page = 0; page < tabs.TabCount; page++)
                {
                    tabs.SelectedIndex = page;
                    Application.DoEvents();
                    if (page == 1)
                    {
                        Check(HasVisibleCenterIcon(Field<Button>(form, "UserActionsButton")),
                            "OPC credential clear button must paint a visible icon");
                        Check(HasVisibleCenterIcon(Field<Button>(form, "PasswordVisibilityButton")),
                            "password visibility button must paint a visible icon");
                    }
                    CheckVisibleText(form);
                    foreach (var grid in Descendants(form).OfType<DataGridView>().Where(grid => grid.Visible))
                    {
                        Readable(grid.ColumnHeadersDefaultCellStyle.ForeColor, grid.ColumnHeadersDefaultCellStyle.BackColor, "table header");
                        foreach (DataGridViewRow row in grid.Rows)
                        foreach (DataGridViewCell cell in row.Cells)
                        {
                            var style = cell.InheritedStyle;
                            Readable(style.ForeColor, style.BackColor, grid.Name + " cell " + cell.ColumnIndex);
                            Readable(style.SelectionForeColor, style.SelectionBackColor, grid.Name + " selected cell " + cell.ColumnIndex);
                        }
                    }
                    SaveThemeScreenshot(form, screenshots, language + "-page-" + page);
                }
                tabs.SelectedIndex = 0;
                typeof(MainForm).GetMethod("ShowReportSuccess", PrivateInstance)!.Invoke(form, null);
                var notice = Descendants(form).OfType<Label>().Single(label => label.Name == "ReportSuccessLabel");
                Check(notice.Visible && notice.ForeColor.G > notice.ForeColor.R && notice.ForeColor.G > notice.ForeColor.B,
                    "export success notice must be visible and green");
                Readable(notice.ForeColor, notice.BackColor, "export success notice");
                SaveThemeScreenshot(form, screenshots, language + "-export-success");
                typeof(MainForm).GetMethod("HideReportSuccess", PrivateInstance)!.Invoke(form, null);
                form.TopMost = true;
                form.Activate();
                Application.DoEvents();
                foreach (var name in new[] { "DComEasy.App.Reports.ReportExportDialog", "DComEasy.App.StartupSplash", "DComEasy.App.CloseChoiceDialog", "DComEasy.App.SelectableMessageDialog", "DComEasy.App.OpcRefreshIntervalDialog" })
                {
                    var args = name.EndsWith("ReportExportDialog") ? new object[] { false }
                        : name.EndsWith("CloseChoiceDialog") ? new object[] { false, true }
                        : name.EndsWith("SelectableMessageDialog") ? new object?[] { "请确认配置 / Confirm configuration", "操作确认 / Confirmation", MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, true, null, 204 }
                        : name.EndsWith("OpcRefreshIntervalDialog") ? new object[] { 5 }
                        : Array.Empty<object>();
                    using var dialog = (Form)Activator.CreateInstance(assembly.GetType(name)!, BindingFlags.Instance | BindingFlags.NonPublic, null, args, null)!;
                    dialog.Show(form);
                    dialog.Location = new Point(form.Left + (form.Width - dialog.Width) / 2,
                        form.Top + (form.Height - dialog.Height) / 2);
                    Application.DoEvents();
                    var dialogHeader = Descendants(dialog).Single(control => control.GetType().Name == "DialogHeader");
                    Check(dialogHeader.BackColor == Color.White,
                        $"{dialog.GetType().Name} header must use the light workbench surface");
                    CheckVisibleText(dialog);
                    SaveThemeScreenshot(dialog, screenshots, language + "-" + dialog.GetType().Name);
                    if (language == "zh-CN" && screenshots is not null)
                    {
                        const int margin = 20;
                        using var desktopCapture = new Bitmap(dialog.Width + 2 * margin, dialog.Height + 2 * margin);
                        using var graphics = Graphics.FromImage(desktopCapture);
                        graphics.CopyFromScreen(dialog.PointToScreen(new Point(-margin, -margin)), Point.Empty, desktopCapture.Size);
                        desktopCapture.Save(Path.Combine(screenshots, "zh-CN-" + dialog.GetType().Name + "-desktop-context.png"));
                    }
                }
                form.TopMost = false;
            }
        }
        finally { UiText.Select(previous.Name); }
    }

    private static bool HasVisibleCenterIcon(Button button)
    {
        using var bitmap = new Bitmap(button.Width, button.Height);
        button.DrawToBitmap(bitmap, button.ClientRectangle);
        var left = button.Width / 4;
        var top = button.Height / 4;
        var background = bitmap.GetPixel(left, top).ToArgb();
        for (var y = top; y < button.Height - top; y++)
        for (var x = left; x < button.Width - left; x++)
            if (bitmap.GetPixel(x, y).ToArgb() != background) return true;
        return false;
    }

    // A half-pixel stroke with the default pixel offset clips its bottom/right
    // antialiasing band. Render the real shell to catch unequal edge thickness.
    private static void CheckButtonBorderSymmetry()
    {
        var type = typeof(MainForm).Assembly.GetType("DComEasy.App.ThemedButton")!;
        foreach (var size in new[] { new Size(92, 42), new Size(115, 53), new Size(138, 63) })
        foreach (var state in new[] { "normal", "hover", "pressed", "disabled" })
        {
            using var parent = new Panel { BackColor = Color.White, Size = size };
            using var button = (Button)Activator.CreateInstance(type, true)!;
            button.Size = size;
            parent.Controls.Add(button);
            if (state == "hover") typeof(Control).GetMethod("OnMouseEnter", PrivateInstance)!.Invoke(button, [EventArgs.Empty]);
            if (state == "pressed") typeof(Control).GetMethod("OnMouseDown", PrivateInstance)!.Invoke(button, [new MouseEventArgs(MouseButtons.Left, 1, 8, 8, 0)]);
            if (state == "disabled") button.Enabled = false;
            using var bitmap = new Bitmap(size.Width, size.Height);
            button.DrawToBitmap(bitmap, new Rectangle(Point.Empty, size));
            var top = Enumerable.Range(0, 4).Select(i => bitmap.GetPixel(size.Width / 2, i).ToArgb()).ToArray();
            var bottom = Enumerable.Range(0, 4).Select(i => bitmap.GetPixel(size.Width / 2, size.Height - 1 - i).ToArgb());
            var left = Enumerable.Range(0, 4).Select(i => bitmap.GetPixel(i, size.Height / 2).ToArgb());
            var right = Enumerable.Range(0, 4).Select(i => bitmap.GetPixel(size.Width - 1 - i, size.Height / 2).ToArgb());
            Check(top.SequenceEqual(bottom) && top.SequenceEqual(left) && top.SequenceEqual(right),
                $"button {size} {state}: all four border pixel profiles must match");
            Check(top[0] != top[3], "button border must be visible");
        }
    }

    private static void CheckInputBorderSymmetry()
    {
        var type = typeof(MainForm).Assembly.GetType("DComEasy.App.InputShellPanel")!;
        foreach (var size in new[] { new Size(260, 40), new Size(171, 39), new Size(325, 50), new Size(390, 60) })
        {
            using var parent = new Panel { BackColor = Color.White, Size = size };
            using var shell = (Control)Activator.CreateInstance(type, true)!;
            shell.Size = size;
            parent.Controls.Add(shell);
            using var bitmap = new Bitmap(size.Width, size.Height);
            shell.DrawToBitmap(bitmap, new Rectangle(Point.Empty, size));
            var top = Enumerable.Range(0, 4).Select(i => bitmap.GetPixel(size.Width / 2, i).ToArgb()).ToArray();
            var bottom = Enumerable.Range(0, 4).Select(i => bitmap.GetPixel(size.Width / 2, size.Height - 1 - i).ToArgb()).ToArray();
            var left = Enumerable.Range(0, 4).Select(i => bitmap.GetPixel(i, size.Height / 2).ToArgb()).ToArray();
            var right = Enumerable.Range(0, 4).Select(i => bitmap.GetPixel(size.Width - 1 - i, size.Height / 2).ToArgb()).ToArray();
            Check(top.SequenceEqual(bottom), $"input {size}: top and bottom border pixels must match");
            Check(left.SequenceEqual(right), $"input {size}: left and right border pixels must match");
            Check(top.SequenceEqual(left), $"input {size}: all four edges must have the same thickness and shade");
            Check(top.Any(pixel => Contrast(Color.FromArgb(pixel), Color.White) >= 1.5),
                $"input {size}: border must be visible, not just symmetrically absent");
            Check(bitmap.GetPixel(0, 0).ToArgb() == Color.White.ToArgb(),
                $"input {size}: rounded corners must remain clear");
        }
    }

    private static void CheckInputFocusBorder(string? screenshots)
    {
        var assembly = typeof(MainForm).Assembly;
        var theme = assembly.GetType("DComEasy.App.UiTheme")!;
        Color Token(string name) => (Color)theme.GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        using var window = new Form { ClientSize = new Size(320, 130), BackColor = Color.White };
        var shell = (TableLayoutPanel)Activator.CreateInstance(assembly.GetType("DComEasy.App.InputShellPanel")!, true)!;
        shell.Bounds = new Rectangle(20, 20, 260, 40);
        shell.ColumnCount = shell.RowCount = 1;
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var nested = new Panel { Dock = DockStyle.Fill, Margin = new Padding(6) };
        var input = new TextBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
        nested.Controls.Add(input);
        shell.Controls.Add(nested);
        var other = new Button { Text = "Next", Location = new Point(20, 80) };
        window.Controls.AddRange([shell, other]);
        window.Show();
        foreach (var focused in new[] { false, true, false })
        {
            (focused ? (Control)input : other).Focus();
            Application.DoEvents();
            Check(input.Focused == focused, "focus border test must move real keyboard focus");
            using var bitmap = new Bitmap(shell.Width, shell.Height);
            shell.DrawToBitmap(bitmap, shell.ClientRectangle);
            var expected = Token(focused ? "Accent" : "BorderStrong");
            Check(bitmap.GetPixel(shell.Width / 2, 0).ToArgb() == expected.ToArgb(),
                focused ? "focused nested input must show a blue outline" : "unfocused input must restore its gray outline");
            SaveThemeScreenshot(window, screenshots, focused ? "input-focused" : "input-unfocused");
        }
    }

    private static MachineInspectionSnapshot DesignReferenceSnapshot(string language)
    {
        var chinese = language == "zh-CN";
        string L(string zh, string en) => chinese ? zh : en;
        InspectionItem Item(string categoryId, string categoryZh, string categoryEn,
            string nameZh, string nameEn, string valueZh, string valueEn,
            InspectionStatus status, string requiredZh = "", string requiredEn = "", string? detailZh = null,
            string? detailEn = null) => new(L(categoryZh, categoryEn), L(nameZh, nameEn), L(valueZh, valueEn), status,
                L(detailZh ?? "", detailEn ?? ""))
            {
                CategoryId = categoryId,
                RequiredValue = L(requiredZh, requiredEn)
            };
        return Snapshot() with
        {
            DcomRolePermissions = Snapshot().DcomConfigurationPermissions,
            Items =
            [
                Item("WINDOWS", "系统基础配置", "System basics", "操作系统", "Operating system",
                    "Windows 10 Enterprise 22H2", "Windows 10 Enterprise 22H2", InspectionStatus.Passed),
                Item("WINDOWS", "系统基础配置", "System basics", "OPC Core Components 版本", "OPC Core Components version",
                    "3.0.0.1", "3.0.0.1", InspectionStatus.Passed),
                Item("DCOM", "DCOM 配置", "DCOM configuration", "DCOM 已启用", "DCOM enabled",
                    "是", "Yes", InspectionStatus.Passed),
                Item("DCOM", "DCOM 配置", "DCOM configuration", "DCOM 默认身份验证级别", "Default authentication level",
                    "RPC_C_AUTHN_LEVEL_PKT_INTEGRITY", "RPC_C_AUTHN_LEVEL_PKT_INTEGRITY", InspectionStatus.Passed),
                Item("DCOM", "DCOM 配置", "DCOM configuration", "DCOM 默认模拟级别", "Default impersonation level",
                    "RPC_C_IMP_LEVEL_IMPERSONATE", "RPC_C_IMP_LEVE...", InspectionStatus.Passed),
                Item("OPC", "服务与组件", "Services and components", "Windows 防火墙 (DCOM-In)", "Windows Firewall (DCOM-In)",
                    "已启用（规则组: DCOM）", "Enabled (rule group: DCOM)", InspectionStatus.Warning),
                Item("OPC", "服务与组件", "Services and components", "OPCEnum 服务", "OPCEnum service",
                    "已停止", "Stopped", InspectionStatus.Failed, "已启动", "Running",
                    "OPCEnum 服务用于枚举本机上的 OPC 服务器。如果该服务未启动，可能导致无法发现 OPC 服务器。请在 Windows 服务中启动该服务。",
                    "OPCEnum discovers local OPC servers. Start it in Windows Services."),
                Item("OPC", "权限配置", "Permissions", "OPC DA 公共组", "OPC DA public group",
                    "OPC_USERS", "OPC_USERS", InspectionStatus.Passed)
            ]
        };
    }

    private static void CheckVisibleText(Control root)
    {
        foreach (var control in Descendants(root).Where(control => control.Visible))
        {
            var type = control.GetType();
            if (type.GetProperty("EffectiveForegroundColor", PrivateInstance) is { } foregroundProperty
                && type.GetProperty("EffectiveBackgroundColor", PrivateInstance) is { } backgroundProperty)
            {
                Readable((Color)foregroundProperty.GetValue(control)!, (Color)backgroundProperty.GetValue(control)!, type.Name);
            }
            else if (control is Label or TextBoxBase or ComboBox or CheckBox or RadioButton)
            {
                var background = control.BackColor;
                for (var parent = control.Parent; background.A == 0 && parent is not null; parent = parent.Parent)
                    background = parent.BackColor;
                Readable(control.ForeColor, background, type.Name + " " + control.Name);
            }
        }
    }

    private static void Readable(Color foreground, Color background, string context) =>
        Check(Contrast(foreground, background) >= (foreground.ToArgb() == Color.FromArgb(232, 134, 0).ToArgb() ? 2.4 : 2.65),
            $"{context} text contrast must remain legible with the approved palette (actual {Contrast(foreground, background):F2}:1)");

    private static double Contrast(Color a, Color b) =>
        (Math.Max(Luminance(a), Luminance(b)) + .05) / (Math.Min(Luminance(a), Luminance(b)) + .05);

    private static double Luminance(Color color)
    {
        static double Linear(byte value) => value / 255d <= .04045 ? value / 255d / 12.92 : Math.Pow((value / 255d + .055) / 1.055, 2.4);
        return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
    }

    private static void SaveThemeScreenshot(Form form, string? directory, string name)
    {
        if (directory is null) return;
        Directory.CreateDirectory(directory);
        using var bitmap = new Bitmap(form.Width, form.Height);
        // Capture only this window; desktop capture can include unrelated apps
        // when the user changes focus during the automated test.
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
        bitmap.Save(Path.Combine(directory, name + ".png"));
        if (name == "zh-CN-page-0")
        {
            form.Activate();
            Application.DoEvents();
            using var desktop = new Bitmap(form.Width, form.Height);
            using var graphics = Graphics.FromImage(desktop);
            graphics.CopyFromScreen(form.PointToScreen(Point.Empty), Point.Empty, form.Size);
            desktop.Save(Path.Combine(directory, name + "-desktop.png"));
        }
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

}
