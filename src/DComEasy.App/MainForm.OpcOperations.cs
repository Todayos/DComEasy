using DComEasy.Core.Common;
using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private bool _opcWorkBusy;
    private CancellationTokenSource? _opcCancellation;
    private Task _opcWork = Task.CompletedTask;

    private async Task RunOpcOperationAsync(Func<CancellationToken, Task> action, bool background = false)
    {
        if (!background && _opcWorkBusy && _opcAutoRefreshing)
        {
            _opcCancellation?.Cancel();
            await _opcWork;
        }
        if (_isBusy || _opcWorkBusy || IsDisposed || Disposing) return;
        _opcWork = ExecuteOpcOperationAsync(action, background);
        await _opcWork;
    }

    private async Task ExecuteOpcOperationAsync(Func<CancellationToken, Task> action, bool background)
    {
        _opcWorkBusy = true;
        _opcAutoRefreshing = background;
        using var cancellation = new CancellationTokenSource();
        _opcCancellation = cancellation;
        UpdateOpcNodeButtons();
        try { await action(cancellation.Token); }
        catch (OperationCanceledException)
        {
            if (!background && !IsDisposed && !Disposing && _hasOpcTarget)
                BindOpcStatusText(() => UiText.Get("App.Nodes.Cancelled"));
        }
        catch (Exception exception)
        {
            if (!IsDisposed && !Disposing && !cancellation.IsCancellationRequested)
                SetOpcNodeStatus(BackendText.FromException(exception));
        }
        finally
        {
            _opcCancellation = null;
            _opcWorkBusy = false;
            _opcAutoRefreshing = false;
            if (!IsDisposed && !Disposing) UpdateOpcNodeButtons();
        }
    }
}
