using DComEasy.Core.Localization;
namespace DComEasy.App;

public partial class MainForm
{
    private readonly ClosePreference _closePreference = new();
    private NotifyIcon? _trayIcon;
    private Icon? _applicationIcon;
    private Icon? _trayApplicationIcon;
    private bool _exitRequested;
    private FormWindowState _restoredWindowState = FormWindowState.Normal;

    private void InitializeWindowLifetime()
    {
        var menu = new ContextMenuStrip(components!) { Font = UiTheme.BodyFont() };
        menu.BackColor = UiTheme.SurfaceRaised;
        menu.ForeColor = UiTheme.Text;
        // Show only for bare sidebar space. A form-level menu is inherited by child controls.
        var sidebar = InspectionNavigationButton.Parent!;
        sidebar.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && sidebar.ClientRectangle.Contains(e.Location)
                && sidebar.GetChildAtPoint(e.Location) is null)
                menu.Show(sidebar, e.Location);
        };
        UiBindings.Bind(menu.Items.Add("", null, (_, _) => RestoreFromTray()), "Text", () => UiText.Get("App.MainForm_WindowLifetime.OpenDComEasy"));
        UiBindings.Bind(menu.Items.Add("", null, (_, _) =>
        {
            SaveClosePreference(CloseAction.Ask);
            RestoreFromTray();
        }), "Text", () => UiText.Get("App.MainForm_WindowLifetime.ResetClosePreference"));
        menu.Items.Add(new ToolStripSeparator());
        UiBindings.Bind(menu.Items.Add("", null, (_, _) =>
        {
            RestoreFromTray();
            _exitRequested = true;
            Close();
        }), "Text", () => UiText.Get("App.MainForm_WindowLifetime.Exit"));
        _trayApplicationIcon = new Icon(_applicationIcon!, SystemInformation.SmallIconSize);
        _trayIcon = new NotifyIcon(components!)
        {
            Text = "DComEasy", Icon = _trayApplicationIcon,
            ContextMenuStrip = menu, Visible = false
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
        FormClosing += HandleWindowClosing;
    }

    private void HandleWindowClosing(object? sender, FormClosingEventArgs e)
    {
        if (_monitoringCloseInProgress && !_monitoringShutdownComplete)
        {
            e.Cancel = true;
            return;
        }
        // Shutdown resumes Close after the user's decision has already been accepted.
        if (e.CloseReason == CloseReason.UserClosing && !_monitoringShutdownComplete)
        {
            var action = _exitRequested ? CloseAction.Exit : _closePreference.Read();
            _exitRequested = false;
            if (action == CloseAction.Ask || (action == CloseAction.Exit && (_isBusy || _hasConfigurationDraft)))
            {
                using var choice = new CloseChoiceDialog(_isBusy, _hasConfigurationDraft);
                if (choice.ShowDialog(this) != DialogResult.OK)
                {
                    e.Cancel = true;
                    return;
                }
                action = choice.Action;
                if (choice.Remember) SaveClosePreference(action);
            }
            if (action == CloseAction.MinimizeToTray)
            {
                e.Cancel = true;
                if (WindowState != FormWindowState.Minimized) _restoredWindowState = WindowState;
                _trayIcon!.Visible = true;
                Hide();
                return;
            }
        }
        if (_monitoringServices is not null && !_monitoringShutdownComplete)
        {
            e.Cancel = true;
            _ = CloseMonitoringAsync();
            return;
        }
        ClearPasswords();
        if (_trayIcon is not null) _trayIcon.Visible = false;
    }

    private void RestoreFromTray()
    {
        var wasHidden = !Visible;
        Show();
        if (wasHidden) WindowState = _restoredWindowState;
        Activate();
        if (_trayIcon is not null) _trayIcon.Visible = false;
    }

    private void SaveClosePreference(CloseAction action)
    {
        try { _closePreference.Save(action); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            SelectableMessageDialog.Show(this, UiText.Get("App.MainForm_WindowLifetime.CouldNotSaveTheClosePreferenceYou") + exception.Message,
                UiText.Get("App.MainForm_WindowLifetime.ClosePreferenceNotSaved"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}
