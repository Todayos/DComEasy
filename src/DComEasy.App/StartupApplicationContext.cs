using DComEasy.Core.Localization;

namespace DComEasy.App;

internal sealed class StartupApplicationContext : ApplicationContext
{
    private readonly StartupSplash _splash = new();
    private readonly Func<MainForm> _createMainForm;
    private MainForm? _window;
    private bool _finished;
    private bool _closingSplash;
    private bool _forwardingClose;

    internal StartupApplicationContext(Func<MainForm> createMainForm)
    {
        _createMainForm = createMainForm;
        MainForm = _splash;
        _splash.Shown += Initialize;
        _splash.FormClosing += SplashClosing;
        _splash.Show();
    }

    private async void Initialize(object? sender, EventArgs e)
    {
        _splash.Shown -= Initialize;
        _splash.Refresh();
        await Task.Yield();
        if (_splash.IsDisposed) return;
        try
        {
            _window = _createMainForm(); // WinForms controls must be constructed on the UI thread.
            _splash.SetProgress(15, UiText.Get("App.Startup.PreparingWindow"));
            _splash.Refresh();
            MainForm = _window; // Closing the splash after handoff must not end the message loop.
            _window.Disposed += WindowDisposed;
            _window.Shown += Complete;
            _window.Show();
        }
        catch (Exception exception)
        {
            if (!_splash.IsDisposed)
                SelectableMessageDialog.Show(_splash, UiText.Render(DComEasy.Core.Common.BackendText.FromException(exception)),
                    UiText.Get("App.Startup.Failed"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            _window?.Dispose();
            CloseSplash();
            ExitThread();
        }
    }

    private void Complete(object? sender, EventArgs e)
    {
        if (_finished) return;
        _splash.SetProgress(100, UiText.Get("App.Startup.Ready"));
        _splash.Refresh();
        CloseSplash();
        if (_window is { IsDisposed: false, Visible: true } window && window.WindowState != FormWindowState.Minimized)
        {
            window.Activate();
        }
    }

    private void SplashClosing(object? sender, FormClosingEventArgs e)
    {
        // WinForms notifies owned windows before the owner's close confirmation.
        // Do not forward that notification back to the owner and recursively close it.
        if (_closingSplash || _forwardingClose || e.CloseReason == CloseReason.FormOwnerClosing
            || _window is null || _window.IsDisposed) return;
        // Keep the product's existing close/minimize confirmation behavior during window initialization.
        e.Cancel = true;
        _splash.Hide();
        _forwardingClose = true;
        try { _window.Close(); }
        finally { _forwardingClose = false; }
        if (!_finished && !_window.IsDisposed && _window.Visible) _splash.Show(_window);
    }

    private void WindowDisposed(object? sender, EventArgs e) => CloseSplash();

    private void CloseSplash()
    {
        _finished = true;
        _closingSplash = true;
        if (!_splash.IsDisposed) _splash.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CloseSplash();
            if (_window is not null)
            {
                _window.Shown -= Complete;
                _window.Disposed -= WindowDisposed;
            }
        }
        base.Dispose(disposing);
    }
}
