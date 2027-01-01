using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private System.Windows.Forms.Timer? _credentialAutoTimer;
    private ToolTip? _credentialStatusToolTip;
    private Label _credentialHint = null!;
    private int _credentialEditRevision;
    private int _lastAutomaticValidationRevision = -1;
    private bool _credentialAutoAllowFocused;
    private bool _credentialAutoPending;
    private Func<string>? _userStatusMessage;

    private void InitializeCredentialAutoValidation()
    {
        _credentialAutoTimer = new System.Windows.Forms.Timer(components!) { Interval = 400 };
        _credentialAutoTimer.Tick += async (_, _) =>
        {
            _credentialAutoTimer.Stop();
            await RunCredentialAutoValidationAsync(force: false);
        };
        _credentialStatusToolTip = new ThemedToolTip(components!);
        UserNameTextBox.Leave += (_, _) => QueueAfterCredentialFocusChanges();
        PasswordTextBox.Leave += (_, _) => QueueAfterCredentialFocusChanges();
        PasswordTextBox.KeyDown += async (_, args) =>
        {
            if (args.KeyCode != Keys.Enter) return;
            args.Handled = true;
            args.SuppressKeyPress = true;
            _credentialAutoTimer.Stop();
            await RunCredentialAutoValidationAsync(force: true);
        };
        UserStatusIcon.Click += async (_, _) => await RunCredentialAutoValidationAsync(force: true);
        UserStatusIcon.KeyDown += async (_, args) =>
        {
            if (args.KeyCode is not (Keys.Enter or Keys.Space)) return;
            args.Handled = true;
            args.SuppressKeyPress = true;
            await RunCredentialAutoValidationAsync(force: true);
        };
        Shown += (_, _) =>
        {
            _credentialAutoPending = true;
            QueueCredentialAutoValidation(allowFocused: true);
        };
        UiBindings.BindAction(UserStatusIcon, "CredentialStatusToolTip", RefreshCredentialStatusToolTip);
    }

    private void CredentialInputsChanged()
    {
        _credentialEditRevision++;
        _credentialAutoPending = true;
        _credentialAutoTimer?.Stop();
        QueueCredentialAutoValidation();
    }

    private void QueueAfterCredentialFocusChanges()
    {
        if (!IsHandleCreated || IsDisposed || Disposing) return;
        BeginInvoke(new Action(() => QueueCredentialAutoValidation()));
    }

    private void QueueCredentialAutoValidation(bool allowFocused = false)
    {
        if (_credentialAutoTimer is null || !_credentialAutoPending || !IsHandleCreated || IsDisposed || Disposing || _isBusy
            || string.IsNullOrWhiteSpace(UserName) || string.IsNullOrEmpty(Password)
            || _lastAutomaticValidationRevision == _credentialEditRevision)
            return;
        if (!allowFocused && (UserNameTextBox.Focused || PasswordTextBox.Focused)) return;
        _credentialAutoAllowFocused = allowFocused;
        _credentialAutoTimer.Stop();
        _credentialAutoTimer.Start();
    }

    private async Task RunCredentialAutoValidationAsync(bool force)
    {
        if (_isBusy || IsDisposed || Disposing || string.IsNullOrWhiteSpace(UserName)
            || string.IsNullOrEmpty(Password)) return;
        if (!force && (_lastAutomaticValidationRevision == _credentialEditRevision
            || (!_credentialAutoAllowFocused && (UserNameTextBox.Focused || PasswordTextBox.Focused)))) return;
        _credentialAutoTimer?.Stop();
        _credentialAutoPending = false;
        _lastAutomaticValidationRevision = _credentialEditRevision;
        _credentialAutoAllowFocused = false;
        ShowLocalizedUserStatus(() => UiText.Get("App.Configuration.AutoValidating"),
            canCreate: false, isSuccess: false, neutral: true);
        UserStatusIcon.Icon = AppIcon.Refresh;
        UserStatusIcon.ForeColor = UiTheme.Accent;
        await RunAsync(_presenter.VerifyUserSilentlyAsync);
    }

    private void MarkCredentialValidationHandled(string operationName)
    {
        if (operationName is not ("ConfigureAsync" or "TestConnectionAsync" or "PreviewConfigurationAsync"
            or "CreateUserAsync")) return;
        _credentialAutoTimer?.Stop();
        _credentialAutoPending = false;
        _lastAutomaticValidationRevision = _credentialEditRevision;
    }

    private void UpdateUserStatusVisual(bool canCreate, bool isSuccess, bool neutral)
    {
        _credentialHint.Visible = !isSuccess;
        UserStatusIcon.Icon = isSuccess ? AppIcon.Check : canCreate ? AppIcon.Information
            : neutral ? AppIcon.Unset : AppIcon.Error;
        UserStatusIcon.ForeColor = UserStatusLabel.ForeColor;
        CreateUserMenuItem.Enabled = canCreate && !_isBusy;
        RefreshCredentialStatusToolTip();
    }

    private void RefreshCredentialStatusToolTip()
    {
        var status = _userStatusMessage?.Invoke() ?? UserStatusLabel.Text;
        UserStatusIcon.AccessibleName = status;
        UserStatusIcon.AccessibleDescription = UiText.Get("App.Configuration.AutoValidationRetryHint");
        _credentialStatusToolTip?.SetToolTip(UserStatusIcon, UiText.Get("App.Configuration.AutoValidationRetryHint"));
        _credentialStatusToolTip?.SetToolTip(UserStatusLabel, status);
    }
}
