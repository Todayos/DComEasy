using System.Runtime.InteropServices;
using System.Text;
using DComEasy.App;

internal static partial class Program
{
    // Catches a missing embedded face, accidental system-font fallback, or
    // registering only GDI+ (native edits and TextRenderer also need GDI).
    private static void CheckBundledFont()
    {
        const string expectedFamily = "DComEasy Report Sans";
        var assembly = typeof(MainForm).Assembly;
        foreach (var name in new[] { "ReportSans.ttf", "ReportSans-Bold.ttf", "AppIcon.ico", "QuestionFilled.png" })
        {
            using var resource = assembly.GetManifestResourceStream("DComEasy.App." + name);
            Check(resource is { Length: > 0 }, $"{name}: required visual asset must be embedded");
        }
        using var form = new NonActivatingMainForm
        {
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000), Size = new Size(1920, 1028)
        };
        form.Show();
        var tabs = Field<TabControl>(form, "MainTabs");
        var fontErrors = new HashSet<string>();
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
            for (var page = 0; page < tabs.TabCount; page++)
            {
                tabs.SelectedIndex = page;
                Application.DoEvents();
                foreach (var control in Descendants(form).Where(c => c.Visible))
                {
                    if (control.Font.Name != expectedFamily)
                        fontErrors.Add($"{control.GetType().Name}/{control.Name}: {control.Font.Name}");
                    if (control is TextBoxBase && control.IsHandleCreated)
                    {
                        var hfont = FontSendMessage(control.Handle, 0x0031 /* WM_GETFONT */, IntPtr.Zero, IntPtr.Zero);
                        CheckNativeFont(hfont, expectedFamily, "native edit " + control.Name);
                    }
                }
            }
        }
        Check(fontErrors.Count == 0, "All pages must use the embedded family: " + string.Join(", ", fontErrors.Take(12)));
        var components = Field<System.ComponentModel.IContainer>(form, "components");
        var menus = components.Components.OfType<ContextMenuStrip>()
            .Concat(Descendants(form).Select(c => c.ContextMenuStrip).OfType<ContextMenuStrip>()).Distinct();
        foreach (var menu in menus)
        {
            Check(menu.Font.Name == expectedFamily && menu.Font.SizeInPoints == 9.25f,
                $"context menu {menu.Name}: use the bundled body font, not SystemFonts.MenuFont");
            CheckMenuFonts(menu.Items, expectedFamily);
        }
        var tips = components.Components.OfType<ToolTip>().ToArray();
        Check(tips.All(t => t.OwnerDraw), "application tooltips must draw with the bundled font instead of the OS tooltip font");
        var radios = Descendants(form).OfType<RadioButton>().ToArray();
        Check(radios.Length == 6 && radios.All(r => tips.Any(t => t.OwnerDraw && !string.IsNullOrEmpty(t.GetToolTip(r)))),
            "all seven authentication choices must use the bundled-font tooltip");
        var tableFont = Field<DataGridView>(form, "DcomRolePermissionsGrid").DefaultCellStyle.Font!;
        Check(tableFont.SizeInPoints == 9.25f && tableFont.Bold, "bundling must not change the established body size or weight");
        foreach (var style in new[] { FontStyle.Regular, FontStyle.Bold })
        {
            using var font = (Font)assembly.GetType("DComEasy.App.UiTheme")!
                .GetMethod("CreateFont", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(null, [9.25f, style, GraphicsUnit.Point])!;
            // Independently read from the shipped TTF outlines (units/em=1000).
            // A family-name check cannot detect GDI+ silently synthesizing Bold.
            using var outline = new System.Drawing.Drawing2D.GraphicsPath();
            outline.AddString("I", font.FontFamily, (int)style, 1000, Point.Empty, StringFormat.GenericTypographic);
            var bounds = outline.GetBounds();
            var expectedWidth = style == FontStyle.Bold ? 148f : 92f;
            var expectedHeight = style == FontStyle.Bold ? 741f : 733f;
            Check(Math.Abs(bounds.Width - expectedWidth) < 1 && Math.Abs(bounds.Height - expectedHeight) < 1,
                $"{style}: GDI+ must use the real embedded outline, not a replacement or synthesized face ({bounds.Size})");
            var hfont = font.ToHfont();
            try { CheckNativeFont(hfont, expectedFamily, style.ToString()); }
            finally { FontDeleteObject(hfont); }
        }
        form.Hide();
    }

    private static void CheckMenuFonts(ToolStripItemCollection items, string family)
    {
        foreach (var item in items.OfType<ToolStripMenuItem>())
        {
            Check(item.Font.Name == family && item.Font.SizeInPoints == 9.25f,
                $"menu item {item.Name}: nested items must inherit the bundled body font");
            if (item.HasDropDownItems) CheckMenuFonts(item.DropDownItems, family);
        }
    }

    private static void CheckNativeFont(IntPtr font, string expectedFamily, string context)
    {
        var dc = FontCreateCompatibleDC(IntPtr.Zero);
        var previous = FontSelectObject(dc, font);
        try
        {
            var face = new StringBuilder(128);
            FontGetTextFace(dc, face.Capacity, face);
            Check(face.ToString() == expectedFamily, $"{context}: GDI must use the bundled face, got {face}");
            const string text = "配置诊断默认身份验证级别权限连接测试授权信息已配置需处理中文0123456789ABCxyz•—";
            var glyphs = new ushort[text.Length];
            var result = FontGetGlyphIndices(dc, text, text.Length, glyphs, 1);
            Check(result != uint.MaxValue && glyphs.All(g => g != ushort.MaxValue),
                $"{context}: bundled face must contain Chinese, English, digits and UI punctuation");
        }
        finally { FontSelectObject(dc, previous); FontDeleteDC(dc); }
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr FontSendMessage(IntPtr window, uint message, IntPtr wparam, IntPtr lparam);
    [DllImport("gdi32.dll", EntryPoint = "CreateCompatibleDC")]
    private static extern IntPtr FontCreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll", EntryPoint = "SelectObject")]
    private static extern IntPtr FontSelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll", EntryPoint = "DeleteObject")]
    private static extern bool FontDeleteObject(IntPtr value);
    [DllImport("gdi32.dll", EntryPoint = "DeleteDC")]
    private static extern bool FontDeleteDC(IntPtr dc);
    [DllImport("gdi32.dll", EntryPoint = "GetTextFaceW", CharSet = CharSet.Unicode)]
    private static extern int FontGetTextFace(IntPtr dc, int count, StringBuilder name);
    [DllImport("gdi32.dll", EntryPoint = "GetGlyphIndicesW", CharSet = CharSet.Unicode)]
    private static extern uint FontGetGlyphIndices(IntPtr dc, string text, int count, [Out] ushort[] glyphs, uint flags);
}
