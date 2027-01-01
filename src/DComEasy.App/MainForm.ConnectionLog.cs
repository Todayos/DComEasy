using DComEasy.Core.Localization;
namespace DComEasy.App;

public partial class MainForm
{
    private readonly ConnectionLogPreference _connectionLogPreference;
    private string _connectionDiagnosticText = "";
    private Action<bool>? _showConnectionDetails;
    private GuideTopic? _connectionAction;

    private void ShowCancelledConnection(string step, TimeSpan elapsed)
    {
        _presenter.InvalidateOpcNodes();
        if (_pendingConnectionHistory is not { } pending) return;
        _currentConnection = pending with { CancelledAfter = elapsed };
        UiBindings.Forget(ConnectionLogTextBox, "Text");
        _probeRender = () =>
        {
            ShowConnectionDetails(UiText.Get("App.Progress.TestCancelled", UiText.Get("App.Progress." + step),
                $"{elapsed.TotalSeconds:F1}"), false, null);
            _connectionSummaryRender?.Invoke();
        };
        _probeRender();
        SaveConnectionHistory(_currentConnection);
        AppendLog(_connectionDiagnosticText);
    }

    private static string ReportSection(string titleKey, string contents) =>
        "\r\n\r\n" + UiText.Get(titleKey) + "\r\n" + contents;

    private void ShowConnectionDetails(string text, bool success, GuideTopic? guide)
    {
        _connectionDiagnosticText = text.ReplaceLineEndings("\r\n");
        _connectionAction = success || guide is GuideTopic.Network or GuideTopic.Rpc or GuideTopic.Dns
            or GuideTopic.Port or GuideTopic.Tcp135 ? null : guide;
        if (_currentConnection is not null)
            _currentConnection = _currentConnection with { Success = success, Details = _connectionDiagnosticText };
        ConnectionLogTextBox.ShowReport(_currentConnection, _connectionDiagnosticText, success);
        if (_connectionHistoryGrid.CurrentRow?.Tag is ConnectionHistoryEntry selected && selected.Id == _currentConnection?.Id)
            RenderConnectionHistoryDetails();
        _connectionActionLink.Visible = _connectionAction.HasValue;
        _showConnectionDetails?.Invoke(!success);
    }

    private void ResetConnectionDetails()
    {
        _connectionDiagnosticText = "";
        _currentConnection = null;
        _connectionAction = null;
        _connectionActionLink.Visible = false;
        _showConnectionDetails?.Invoke(false);
    }

    private int _connectionLogHeight;
    // Diagnostics, configuration, connection, network, monitoring.
    private readonly bool[] _expandedLogPages = new bool[5];
    private bool _updatingLogLayout;
    private LogSplitContainer? _logSplit;
    private Button? _logToggle;
    private Control? _logSection;
    private ToolTip? _logHelpToolTip;
    private ToolTip? _logToggleToolTip;
    private Label? _logBarTitle;
    private int _logEntryCount;

    private void UpdateLogBarCaption()
    {
        if (_logBarTitle is not null)
            _logBarTitle.Text = UiText.Get("App.Inspection.LogCount", _logEntryCount);
    }

    private Control BuildLogWorkspace(Control tabs, Control logSection)
    {
        _logSection = logSection;
        _logSplit = new LogSplitContainer
        {
            Size = new Size(1000, 800), Dock = DockStyle.Fill, Margin = Padding.Empty,
            Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.Panel2,
            BackColor = UiTheme.Window, SplitterWidth = 1, IsSplitterFixed = true,
            Panel1MinSize = 320, Panel2MinSize = 0, SplitterDistance = 691,
            TabStop = false
        };
        _logToggle = new LogToolWindowButton
        {
            Name = "LogToggleButton", Dock = DockStyle.None,
            Size = new Size(32, 40), Anchor = AnchorStyles.Right
        };
        _logToggleToolTip = new ThemedToolTip(components!);
        UiBindings.Bind(_logToggle, "AccessibleDescription", () => UiText.Get("App.MainForm_ConnectionLog.DragTheDividerAboveTheExpandedLog"));
        _logToggle.Click += (_, _) =>
        {
            _expandedLogPages[MainTabs.SelectedIndex] = !_expandedLogPages[MainTabs.SelectedIndex];
            UpdateLogLayout();
        };
        _logSplit.Panel1.Controls.Add(tabs);
        _logSplit.Panel2.Controls.Add(logSection);
        var logBar = new ThemedPanel
        {
            Dock = DockStyle.Bottom, Height = 0, Padding = Padding.Empty,
            BackColor = UiTheme.Surface, Cursor = Cursors.Hand
        };
        var logBarTitle = UiBindings.Bind(new Label
        {
            AutoSize = false, Dock = DockStyle.Fill, Font = UiTheme.BodyFont(strong: true),
            ForeColor = UiTheme.Text, TextAlign = ContentAlignment.MiddleLeft,
            Text = UiText.Get("App.Inspection.LogCount", 0), Cursor = Cursors.Hand
        }, nameof(Label.Text), () => UiText.Get("App.Inspection.LogCount", _logEntryCount));
        _logBarTitle = logBarTitle;
        logBarTitle.Click += (_, _) => _logToggle.PerformClick();
        logBar.Click += (_, _) => _logToggle.PerformClick();
        logBar.Controls.Add(logBarTitle);
        logBar.Controls.Add(_logToggle);
        logBar.SizeChanged += (_, _) => _logToggle.SetBounds(
            logBar.ClientSize.Width - _logToggle.Width - 12,
            (logBar.ClientSize.Height - _logToggle.Height) / 2,
            _logToggle.Width, _logToggle.Height);
        _logToggle.BringToFront();
        _logSplit.Panel2.Controls.Add(logBar);
        _logSplit.SizeChanged += (_, _) => UpdateLogLayout();
        _logSplit.Paint += (_, e) =>
        {
            if (_logSplit.IsSplitterFixed) return;
            var bounds = _logSplit.SplitterRectangle;
            using var background = new SolidBrush(UiTheme.Border);
            e.Graphics.FillRectangle(background, bounds);
            using var grip = new Pen(UiTheme.MutedText, 2);
            e.Graphics.DrawLine(grip, bounds.Width / 2 - 18, bounds.Top + bounds.Height / 2,
                bounds.Width / 2 + 18, bounds.Top + bounds.Height / 2);
        };
        _logSplit.SplitterMoved += (_, _) =>
        {
            if (_updatingLogLayout || _logSplit.IsDragging || !_expandedLogPages[MainTabs.SelectedIndex]) return;
            _connectionLogHeight = (int)Math.Round(_logSplit.Panel2.Height * 96d / DeviceDpi);
            try { _connectionLogPreference.Save(_connectionLogHeight); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            { AppendLog(UiText.Get("App.MainForm_ConnectionLog.CouldNotSaveLogHeightPreference") + exception.Message); }
        };
        return _logSplit;
    }

    private sealed class LogSplitContainer : SplitContainer
    {
        private int? _originalDistance;
        private int _grabOffset;

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                if (_originalDistance.HasValue) parameters.ExStyle |= 0x02000000; // WS_EX_COMPOSITED
                return parameters;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (IsSplitterFixed || e.Button != MouseButtons.Left || !SplitterRectangle.Contains(e.Location))
            {
                base.OnMouseDown(e);
                return;
            }

            // The native SplitContainer tracks an outline and resizes only on release.
            _originalDistance = SplitterDistance;
            _grabOffset = e.Y - SplitterDistance;
            Capture = true;
            UpdateStyles();
        }

        private int Distance(int y) => Math.Clamp(y - _grabOffset, Panel1MinSize,
            Math.Max(Panel1MinSize, Height - SplitterWidth - Panel2MinSize));

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_originalDistance.HasValue) SplitterDistance = Distance(e.Y);
            else base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _originalDistance is int original)
            {
                SplitterDistance = Distance(e.Y);
                _originalDistance = null;
                UpdateStyles();
                Capture = false;
                if (SplitterDistance != original)
                    OnSplitterMoved(new SplitterEventArgs(e.X, e.Y, SplitterRectangle.X, SplitterRectangle.Y));
            }
            base.OnMouseUp(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture && _originalDistance is int original)
            {
                SplitterDistance = original;
                _originalDistance = null;
                UpdateStyles();
            }
            base.OnMouseCaptureChanged(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!_originalDistance.HasValue || keyData != Keys.Escape) return base.ProcessCmdKey(ref msg, keyData);
            Capture = false;
            return true;
        }

        internal bool IsDragging => _originalDistance.HasValue;
    }

    private void UpdateLogLayout()
    {
        if (_logSplit is null || _logToggle is null || _logSection is null || _updatingLogLayout) return;
        _updatingLogLayout = true;
        try
        {
            if (MainTabs.SelectedIndex < 0) return;
            var expanded = _expandedLogPages[MainTabs.SelectedIndex];
            int Scale(int value) => (int)Math.Round(value * DeviceDpi / 96d);
            ((LogToolWindowButton)_logToggle).Expanded = expanded;
            UiBindings.Bind(_logToggle, "AccessibleName", () => expanded ? UiText.Get("App.MainForm_ConnectionLog.CollapseOperationLog") : UiText.Get("App.MainForm_ConnectionLog.ExpandOperationLog"));
            if (_logToggleToolTip is not null)
            {
                if (expanded) _logToggleToolTip.Hide(_logToggle);
                _logToggleToolTip.SetToolTip(_logToggle, expanded ? string.Empty : UiText.Get("App.MainForm_ConnectionLog.ExpandOperationLog15"));
                _logToggleToolTip.Active = !expanded;
            }
            _logToggle.Width = Scale(32);
            _logToggle.Height = Scale(expanded ? 40 : 0);
            _logToggle.Parent!.Height = Scale(expanded ? 74 : 0);
            _logSection.Visible = expanded;
            _logSplit.IsSplitterFixed = !expanded;
            _logSplit.SplitterWidth = Scale(expanded ? 6 : 1);
            _logSplit.Panel2MinSize = Scale(expanded ? 160 : 0);
            var requestedHeight = Scale(expanded ? Math.Max(_connectionLogHeight, 160) : 0);
            var maximumDistance = _logSplit.Height - _logSplit.SplitterWidth - _logSplit.Panel2MinSize;
            if (maximumDistance < _logSplit.Panel1MinSize) return;
            _logSplit.SplitterDistance = Math.Clamp(
                _logSplit.Height - _logSplit.SplitterWidth - requestedHeight,
                _logSplit.Panel1MinSize, maximumDistance);
            _logSplit.Invalidate();
        }
        finally { _updatingLogLayout = false; }
    }
}
