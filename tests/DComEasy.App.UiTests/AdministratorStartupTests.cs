using System.Reflection;
using DComEasy.App;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckAdministratorStartup()
    {
        var entry = typeof(MainForm).Assembly.GetType("DComEasy.App.Program")!;
        var check = entry.GetMethod("CheckAdministratorAccess", BindingFlags.Static | BindingFlags.NonPublic);
        Check(check is not null, "desktop startup must check administrator access without automatically relaunching");
        if (check is null) return;
        var previousLanguage = UiText.Culture.Name;
        try
        {
            foreach (var language in new[] { "zh-CN", "en-US" })
            {
                UiText.Select(language);
                var inspected = false;
                using var timer = new System.Windows.Forms.Timer { Interval = 30 };
                timer.Tick += (_, _) =>
                {
                    var dialog = Application.OpenForms.Cast<Form>()
                        .FirstOrDefault(window => window.GetType().Name == "SelectableMessageDialog");
                    if (dialog is null) return;
                    timer.Stop();
                    var message = Descendants(dialog).OfType<RichTextBox>().Single();
                    Check(message.Text == (language == "zh-CN"
                            ? "请使用管理员权限打开本程序。"
                            : "Please open this application with administrator privileges."),
                        "ordinary startup must show only a concise localized administrator reminder");
                    Check(message.ReadOnly && message.ShortcutsEnabled, "administrator reminder must remain selectable and copyable");
                    Check(!Application.OpenForms.Cast<Form>().Any(window => window is MainForm),
                        "ordinary startup must not enter the configuration window");
                    inspected = true;
                    ((Button)dialog.AcceptButton!).PerformClick();
                };
                timer.Start();
                var allowed = (bool)check.Invoke(null, [false])!;
                Check(inspected && !allowed, "acknowledging the reminder must deny ordinary desktop startup");
                Check(!Application.OpenForms.Cast<Form>().Any(window => window.GetType().Name == "SelectableMessageDialog"),
                    "acknowledging the reminder must close it");

                var windows = Application.OpenForms.Count;
                Check((bool)check.Invoke(null, [true])!, "administrator startup must be allowed");
                Check(Application.OpenForms.Count == windows, "administrator startup must not show a permission reminder");
            }
        }
        finally { UiText.Select(previousLanguage); }
    }
}
