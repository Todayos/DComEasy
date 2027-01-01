using DComEasy.Core.Connections;
using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private readonly OpcRefreshSchedule _opcRefreshSchedule = new();
    private bool _opcAutoRefreshing;
    private IReadOnlyList<string> _opcPollingItems = [];

    private void InitializeOpcRefresh(ContextMenuStrip menu)
    {
        var interval = UiBindings.Bind(new ToolStripMenuItem { Name = "OpcRefreshInterval" }, "Text",
            () => UiText.Get("App.Nodes.Interval"));
        foreach (var seconds in new int?[] { 0, 1, 2, 5, 10, 30, 60 })
        {
            var item = UiBindings.Bind(new ToolStripMenuItem { Tag = seconds, Name = "Interval" + (seconds?.ToString() ?? "Inherit") }, "Text",
                () => seconds is null ? UiText.Get("App.Nodes.Inherit") : seconds == 0 ? UiText.Get("App.Nodes.RefreshOff") : UiText.Get("App.Nodes.Seconds", seconds));
            item.Click += (_, _) => SetOpcInterval(seconds);
            interval.DropDownItems.Add(item);
        }
        var custom = UiBindings.Bind(new ToolStripMenuItem { Name = "IntervalCustom" }, "Text", () => UiText.Get("App.Nodes.CustomInterval"));
        custom.Click += (_, _) =>
        {
            if (OpcContextMonitors().FirstOrDefault() is not { } node) return;
            using var dialog = new OpcRefreshIntervalDialog(_opcRefreshSchedule.Interval(node));
            if (dialog.ShowDialog(this) == DialogResult.OK) SetOpcInterval(dialog.Seconds);
        };
        interval.DropDownItems.Add(custom);
        menu.Items.Add(interval);
        menu.Opening += (_, _) =>
        {
            interval.Enabled = _hasOpcTarget && OpcContextMonitors().Count > 0;
            var selected = OpcContextMonitors();
            var rates = selected.Select(_opcRefreshSchedule.Interval).Distinct().ToArray();
            int? current = rates.Length == 1 ? rates[0] : null;
            foreach (var item in interval.DropDownItems.OfType<ToolStripMenuItem>())
                item.Checked = item != custom && Equals(item.Tag, current);
        };
        var timer = new System.Windows.Forms.Timer(components!) { Interval = 100, Enabled = true };
        timer.Tick += async (_, _) => await RefreshDueOpcValuesAsync();
    }

    private void SetOpcInterval(int? seconds)
    {
        foreach (var node in OpcContextMonitors()) _opcRefreshSchedule.Set(node, seconds);
        if (_opcAutoRefreshing && !_opcPollingItems.Any(IsActivelyMonitored)) _opcCancellation?.Cancel();
        RenderOpcValue();
        BindOpcStatusText(() => UiText.Get("App.Nodes.IntervalHint"));
    }

    private bool IsActivelyMonitored(string itemId) => _opcMonitors.TryGetValue(itemId, out var node)
        && _opcRefreshSchedule.Interval(node) > 0;

    private async Task RefreshDueOpcValuesAsync()
    {
        if (_isBusy || _opcWorkBusy || _opcAutoRefreshing || !_hasOpcTarget || !Visible || IsDisposed || Disposing
            || MainTabs.SelectedIndex != 2 || _connectionResultsTabs.SelectedIndex != 0) return;
        var items = _opcRefreshSchedule.Due(_opcMonitors.Values, DateTimeOffset.UtcNow);
        if (items.Count == 0) return;
        await RunOpcOperationAsync(async token =>
        {
            _opcPollingItems = items;
            _opcRefreshSchedule.Dispatch(items.Select(id => _opcMonitors[id]), DateTimeOffset.UtcNow);
            try { await _presenter.RefreshOpcValuesAsync(items, token); }
            finally
            {
                _opcPollingItems = [];
            }
        }, background: true);
    }
}

internal sealed class OpcRefreshIntervalDialog : RoundedDialog
{
    private readonly NumericUpDown _seconds;
    internal int Seconds => (int)_seconds.Value;

    internal OpcRefreshIntervalDialog(int seconds)
    {
        Text = UiText.Get("App.Nodes.Interval");
        Font = UiTheme.BodyFont();
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(440, 256);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        BackColor = UiTheme.Window;
        ForeColor = UiTheme.Text;
        var content = new Panel();
        var range = new Label { Dock = DockStyle.Top, Height = 32, Text = UiText.Get("App.Nodes.IntervalRange"),
            ForeColor = UiTheme.MutedText, TextAlign = ContentAlignment.MiddleLeft };
        _seconds = new NumericUpDown { Name = "RefreshSeconds", Minimum = 1, Maximum = 3600,
            Value = Math.Clamp(seconds, 1, 3600), BorderStyle = BorderStyle.None,
            Margin = new Padding(10, 0, 6, 0), Anchor = AnchorStyles.Left | AnchorStyles.Right };
        var input = MainForm.InputShell(_seconds);
        input.Dock = DockStyle.Top;
        content.Controls.Add(input);
        content.Controls.Add(range);
        var save = new ThemedButton { Text = UiText.Get("App.SelectableMessageDialog.OK"), DialogResult = DialogResult.OK };
        var cancel = new ThemedButton { Text = UiText.Get("App.Nodes.Cancel"), DialogResult = DialogResult.Cancel };
        UiTheme.StyleButton(save, true); UiTheme.StyleButton(cancel);
        SetDialogContent(new DialogHeader(Text, AppIcon.Clock), content, new DialogFooter(save, cancel));
        AcceptButton = save; CancelButton = cancel;
    }
}
