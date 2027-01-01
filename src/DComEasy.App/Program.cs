using DComEasy.Core.Localization;
using System.Security.Principal;
using DComEasy.Windows.Connections;
using DComEasy.Windows.Monitoring;

namespace DComEasy.App;

static class Program
{
    /// <summary>
    ///  The main entry point for the application.
    /// </summary>
    [STAThread]
    internal static int Main(string[] args)
    {
        if (ProbeCommandLine.TryParse(args, out var childOptions))
        {
            if (childOptions!.Operation == ProbeOperationKind.Monitoring)
                return MonitoringChildRunner.Run(childOptions);
            return ProbeChildRunner.Run(childOptions!);
        }

        UiText.Select(LanguageCatalog.Resolve(new LanguagePreference().Read(),
            System.Globalization.CultureInfo.CurrentUICulture));

        Application.SetColorMode(SystemColorMode.Classic);
        Application.SetDefaultFont(UiTheme.BodyFont());
        ApplicationConfiguration.Initialize();
        if (!CheckAdministratorAccess(IsAdministrator()))
        {
            return 1;
        }

        using var startup = new StartupApplicationContext(CompositionRoot.CreateMainForm);
        Application.Run(startup);
        return 0;
    }

    private static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity)
            .IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static bool CheckAdministratorAccess(bool isAdministrator)
    {
        if (isAdministrator) return true;

        SelectableMessageDialog.Show(
            null,
            UiText.Get("App.Program.OpenAsAdministrator"),
            "DComEasy",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
        return false;
    }
}
