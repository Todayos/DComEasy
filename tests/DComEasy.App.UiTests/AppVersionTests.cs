using System.Reflection;
using DComEasy.App;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckAppVersion(string? expectedVersion = null)
    {
        var assembly = typeof(MainForm).Assembly;
        var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        expectedVersion ??= info.Split('+')[0];
        using var form = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector());
        form.Show();
        var footer = Descendants(form).OfType<Label>().SingleOrDefault(control => control.Name == "ApplicationVersionFooter");
        Check(footer is not null, "sidebar must display the application version");
        if (footer is null) return;
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            UiText.Select(language);
            Application.DoEvents();
            Check(footer.Text.StartsWith("v" + expectedVersion + "\r\n"), "sidebar must read the app assembly version and preserve prerelease labels");
            Check(!footer.Text.Contains('+'), "sidebar must omit build metadata such as commit hashes");
            Check(footer.Text.EndsWith(UiText.Get("App.Sidebar.ProcessArchitecture", IntPtr.Size * 8)),
                "sidebar must display the actual process architecture using the approved footer wording");
            var measured = TextRenderer.MeasureText(footer.Text, footer.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding);
            Check(measured.Width <= footer.ClientSize.Width - footer.Padding.Horizontal
                && measured.Height <= footer.ClientSize.Height - footer.Padding.Vertical,
                "both sidebar lines must fit in Chinese and English");
        }
        var versionType = assembly.GetType("DComEasy.App.AppVersion");
        Check(versionType is not null, "reports and the sidebar must have a shared version source");
        if (versionType is not null)
        {
            var display = versionType.GetProperty("Display", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null);
            Check((string?)display == expectedVersion, "shared version must refer to the app assembly, not the test host");
        }
        UiText.Select("zh-CN");
    }
}
