using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

internal sealed class MonitoringTrendWindow : Form
{
    private MonitoringTaskDraft _definition;
    private readonly Func<Guid, Task<IReadOnlyList<MonitoringBatch>>>? _read;
    private readonly Func<MonitoringTaskDraft?>? _currentDefinition;
    private readonly MonitoringTrendControl _chart = new();
    private readonly MonitoringSampleGrid _samples = new();
    private readonly Label _state = new() { TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly Label _source = new() { TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.Success };
    private readonly ThemedComboBox _points = new() { Name = "TrendPointFilter", Width = 170, Dock = DockStyle.Right };
    private readonly TextBox _status = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None,
        Multiline = true, ScrollBars = ScrollBars.Vertical
    };
    private readonly ThemedButton _pause = new()
    {
        Name = "PauseTrendViewButton", Kind = ThemedButtonKind.Primary, IconOnly = false,
        Icon = ThemedButtonIcon.Pause, GlyphSize = 22, Size = new Size(40, 40), Margin = Padding.Empty,
        Anchor = AnchorStyles.Top | AnchorStyles.Right, Cursor = Cursors.Hand
    };
    private readonly ComboBox _timeWindow = new ThemedComboBox
    {
        Name = "TrendTimeWindow", AccessibleName = "显示范围"
    };
    private readonly System.ComponentModel.IContainer _components = new System.ComponentModel.Container();
    private readonly ThemedToolTip _pauseTip;
    private bool _viewPaused;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    private bool _reading;
    private MonitoringBatch? _lastBatch;
    private readonly CancellationTokenSource _lifetime = new();
    private MonitoringTrendPreview? _preview;
    private MonitoringTaskDraft? _previewDefinition;
    private bool _previewFailed;
    private MonitoringTaskDraft? _failedDefinition;
    private bool _closing;
    private bool _closed;
    private bool _resourcesDisposed;
    private TaskCompletionSource? _refreshDone;
    private readonly Button _retryPreview = MonitoringUi.Button("重试实时采集");
    private readonly GuideLink _trendGuide = new("TrendGuide");
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<MonitoringTaskDraft, CancellationToken, Task<MonitoringTrendPreview>>? PreviewRequested { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<MonitoringTrendPreview, ValueTask>? ReleasePreviewRequested { get; set; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<bool>? IsTaskRunning { get; set; }

    internal MonitoringTrendWindow(MonitoringTaskDraft definition,
        Func<Guid, Task<IReadOnlyList<MonitoringBatch>>>? read, IReadOnlyList<MonitoringBatch> initial,
        Func<MonitoringTaskDraft?>? currentDefinition = null)
    {
        _definition = definition; _read = read; _currentDefinition = currentDefinition;
        _samples.Inspecting += PauseView;
        _state.Font = _source.Font = UiTheme.CreateFont(10.5F);
        _pause.Font = UiTheme.CreateFont(11F);
        _pauseTip = new ThemedToolTip(_components);
        var updatingWindowChoices = false;
        UiBindings.BindAction(_timeWindow, "TrendTimeWindowLanguage", () =>
        {
            updatingWindowChoices = true;
            var selected = Math.Max(0, _timeWindow.SelectedIndex);
            _timeWindow.Items.Clear();
            for (var minute = 1; minute <= 5; minute++)
                _timeWindow.Items.Add($"{minute} {MonitoringUi.Text("分钟")}");
            _timeWindow.SelectedIndex = selected;
            _timeWindow.AccessibleName = MonitoringUi.Text("显示范围");
            updatingWindowChoices = false;
        });
        _timeWindow.SelectedIndexChanged += (_, _) =>
        {
            if (!updatingWindowChoices && _timeWindow.SelectedIndex >= 0)
                _chart.SetVisibleWindow(TimeSpan.FromMinutes(_timeWindow.SelectedIndex + 1));
        };
        UiBindings.BindAction(_pause, "MonitoringViewState", UpdatePauseAction);
        _pause.Click += async (_, _) =>
        {
            _viewPaused = !_viewPaused; UpdatePauseAction();
            if (!_viewPaused) await RefreshAsync();
        };
        UiBindings.BindAction(this, "MonitoringTrendWindowTitle", () =>
            Text = _definition.Name + " - " + MonitoringUi.Text("全部点位趋势"));
        Size = new Size(1150, 780);
        MinimumSize = new Size(720, 480); StartPosition = FormStartPosition.CenterParent;
        Font = UiTheme.BodyFont(); BackColor = UiTheme.Window;
        var tabs = new ThemedTabControl
        {
            Dock = DockStyle.Fill, Font = UiTheme.BodyFont(), DrawMode = TabDrawMode.OwnerDrawFixed,
            SizeMode = TabSizeMode.Fixed, ItemSize = new Size(166, 42), Padding = new Point(12, 6)
        };
        tabs.DrawItem += (_, e) =>
        {
            if (e.Index < 0 || e.Index >= tabs.TabCount) return;
            var bounds = tabs.GetTabRect(e.Index);
            var selected = e.Index == tabs.SelectedIndex;
            using var background = new SolidBrush(UiTheme.Surface);
            e.Graphics.FillRectangle(background, bounds);
            if (selected)
            {
                using var accent = new SolidBrush(UiTheme.Accent);
                e.Graphics.FillRectangle(accent, bounds.Left + 8, bounds.Bottom - 3, bounds.Width - 16, 3);
            }
            using var font = UiTheme.CreateFont(11F);
            AppIcons.Draw(e.Graphics, e.Index == 0 ? AppIcon.Chart : AppIcon.Table,
                new Rectangle(bounds.Left + 10, bounds.Top, 26, bounds.Height), selected ? UiTheme.Accent : UiTheme.MutedText, 20);
            TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, font,
                new Rectangle(bounds.X + 28, bounds.Y, bounds.Width - 36, bounds.Height), selected ? UiTheme.NavigationText : UiTheme.MutedText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
                    | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        };
        var trend = MonitoringUi.Caption(new TabPage { BackColor = UiTheme.Surface }, "实时趋势");
        var legend = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = UiTheme.Surface, Padding = new Padding(8, 7, 6, 2) };
        legend.Controls.Add(_points);
        legend.Paint += (_, e) => _chart.DrawLegend(e.Graphics, legend.ClientRectangle, _points.Left);
        _points.SelectedIndexChanged += (_, _) =>
        {
            _chart.Filter(_points.SelectedItem is MonitoringPoint point ? point.ItemId : null);
            legend.Invalidate();
        };
        _points.DisplayMember = nameof(MonitoringPoint.Name);
        UiBindings.BindAction(_points, "TrendFilter", () =>
        {
            _points.AccessibleName = MonitoringUi.Text("选取点位");
            if (_points.Items.Count > 0) _points.Items[0] = MonitoringUi.Text("全部点位");
            legend.Invalidate();
        });
        trend.Controls.Add(_chart);
        trend.Controls.Add(legend);
        var data = MonitoringUi.Caption(new TabPage { BackColor = UiTheme.Surface }, "采样明细");
        data.Controls.Add(_samples.BuildView());
        tabs.TabPages.AddRange([trend, data]);
        _chart.Inspecting += PauseView;
        _chart.DetailsRequested += batch =>
        {
            PauseView();
            if (_samples.Locate(batch)) tabs.SelectedTab = data;
            else SelectableMessageDialog.Show(this, MonitoringUi.Text("超过最近 1000 条，无法在明细中定位。"),
                MonitoringUi.Text("采样明细"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 10, 12, 10) };
        _status.Font = UiTheme.BodyFont(); _status.BackColor = UiTheme.Surface;
        _status.ForeColor = UiTheme.MutedText; CopyableMessage.Attach(_status);
        var statusHost = new Panel { Dock = DockStyle.Bottom, BackColor = UiTheme.Surface,
            Padding = new Padding(0, 8, 0, 8), Height = 44 };
        var statusActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, Width = 80, Margin = Padding.Empty, WrapContents = false,
            BackColor = UiTheme.Surface
        };
        var details = new ThemedButton
        {
            Name = "TrendStatusDetailsButton", IconOnly = true, Icon = ThemedButtonIcon.Preview,
            Size = new Size(32, 32), Margin = new Padding(8, 0, 0, 0)
        };
        var copy = new ThemedButton
        {
            Name = "CopyTrendStatusButton", IconOnly = true, Icon = ThemedButtonIcon.Copy,
            Size = new Size(32, 32), Margin = new Padding(8, 0, 0, 0)
        };
        UiBindings.BindAction(details, "TrendStatusDetailsCaption", () =>
        {
            details.AccessibleName = MonitoringUi.Text("查看错误详情");
            _pauseTip.SetToolTip(details, details.AccessibleName);
            copy.AccessibleName = MonitoringUi.Text("复制错误详情");
            _pauseTip.SetToolTip(copy, copy.AccessibleName);
        });
        details.Click += (_, _) => _status.ContextMenuStrip!.Items.Find("MessageDetails", false)
            .OfType<ToolStripMenuItem>().Single().PerformClick();
        copy.Click += (_, _) =>
        {
            var selectionStart = _status.SelectionStart;
            var selectionLength = _status.SelectionLength;
            try
            {
                _status.SelectAll();
                _status.ContextMenuStrip!.Items.Find("CopyMessage", false)
                    .OfType<ToolStripMenuItem>().Single().PerformClick();
            }
            finally { _status.Select(selectionStart, selectionLength); }
        };
        statusActions.AutoSize = true;
        statusActions.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        statusActions.Controls.AddRange([_trendGuide, details, copy]);
        statusHost.Controls.Add(_status);
        statusHost.Controls.Add(statusActions);
        void FitStatus()
        {
            var scale = statusHost.DeviceDpi / 96f;
            var inset = (int)Math.Round(8 * scale);
            statusHost.Padding = new Padding(0, inset, 0, inset);
            var measured = TextRenderer.MeasureText(_status.Text, _status.Font,
                new Size(Math.Max(1, _status.ClientSize.Width - SystemInformation.VerticalScrollBarWidth), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding).Height;
            var textHeight = Math.Clamp(measured + 4, Math.Max((int)Math.Round(32 * scale), _status.Font.Height + 4),
                Math.Max((int)Math.Round(32 * scale), _status.Font.Height * 6 + 4));
            statusHost.Height = textHeight + inset * 2;
        }
        statusHost.DpiChangedAfterParent += (_, _) => FitStatus();
        _status.FontChanged += (_, _) => FitStatus();
        _status.TextChanged += (_, _) => FitStatus();
        _status.SizeChanged += (_, _) => FitStatus();
        var content = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface };
        content.Controls.Add(tabs); content.Controls.Add(statusHost); FitStatus();
        var section = MainForm.Section(() => MonitoringUi.Text("全部点位趋势"), content);
        section.Padding = new Padding(16, 60, 16, 12);
        section.Controls.OfType<AppIconControl>().Single().Icon = AppIcon.Chart;
        section.Controls.AddRange([_state, _source]);
        var limit = MonitoringUi.Caption(new Label
        {
            AutoSize = true, ForeColor = UiTheme.MutedText, Visible = false
        }, "最近 1000 条");
        section.Controls.Add(limit);
        var timeWindowHost = new Panel { BackColor = UiTheme.Surface,
            Anchor = AnchorStyles.Top | AnchorStyles.Right, Margin = Padding.Empty };
        var timeWindowLabel = MonitoringUi.Caption(new Label
        {
            AutoSize = false, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.MutedText,
            Margin = Padding.Empty
        }, "显示范围");
        timeWindowHost.Controls.Add(timeWindowLabel); timeWindowHost.Controls.Add(_timeWindow);
        section.Controls.Add(timeWindowHost); timeWindowHost.BringToFront();
        section.Controls.Add(_pause); _pause.BringToFront();
        void FitPauseAction()
        {
            var scale = _pause.DeviceDpi / 96f;
            var wide = section.Width >= 900 * scale;
            _pause.IconOnly = !wide;
            _pause.Size = new Size((int)Math.Round((wide ? 152 : 40) * scale), (int)Math.Round(40 * scale));
            _pause.Location = new Point(section.ClientSize.Width - (int)Math.Round(16 * scale) - _pause.Width,
                Math.Max(0, (section.Padding.Top - _pause.Height) / 2));
            var gap = (int)Math.Round(12 * scale);
            var labelWidth = (int)Math.Round(72 * scale);
            var comboWidth = (int)Math.Round(120 * scale);
            timeWindowHost.Size = new Size(labelWidth + gap + comboWidth, _pause.Height);
            timeWindowHost.Location = new Point(_pause.Left - gap - timeWindowHost.Width, _pause.Top);
            timeWindowLabel.SetBounds(0, 0, labelWidth, timeWindowHost.Height);
            limit.Location = new Point(_pause.Left - gap - limit.Width, _pause.Top + (_pause.Height - limit.Height) / 2);
            var title = section.Controls["SectionTitleLabel"]!;
            title.Top = Math.Max(0, (section.Padding.Top - title.Height) / 2);
            foreach (var icon in section.Controls.OfType<AppIconControl>())
                icon.Top = Math.Max(0, (section.Padding.Top - icon.Height) / 2);
            var stateLeft = title.Right + gap;
            var free = (tabs.SelectedIndex == 1 ? limit.Left : timeWindowHost.Left) - stateLeft - gap;
            _state.SetBounds(stateLeft, _pause.Top, Math.Clamp(free, 0, (int)(116 * scale)), _pause.Height);
            _source.SetBounds(_state.Right, _pause.Top, Math.Max(0, free - _state.Width), _pause.Height);
            _source.Visible = _source.Width >= 110 * scale && _viewPaused;
            _timeWindow.Width = comboWidth;
            _timeWindow.Location = new Point(labelWidth + gap,
                Math.Max(0, (timeWindowHost.Height - _timeWindow.Height) / 2));
        }
        tabs.SelectedIndexChanged += (_, _) =>
        {
            timeWindowHost.Visible = tabs.SelectedIndex == 0;
            limit.Visible = tabs.SelectedIndex == 1;
            statusHost.Visible = tabs.SelectedIndex == 0 || _previewFailed;
            FitPauseAction();
        };
        limit.SizeChanged += (_, _) => FitPauseAction();
        section.Controls["SectionTitleLabel"]!.SizeChanged += (_, _) => FitPauseAction();
        section.SizeChanged += (_, _) => FitPauseAction();
        _pause.DpiChangedAfterParent += (_, _) => FitPauseAction();
        body.Controls.Add(section); FitPauseAction();
        Controls.Add(body);
        _retryPreview.Dock = DockStyle.Top; _retryPreview.Height = 32; _retryPreview.Visible = false;
        _retryPreview.Click += async (_, _) =>
        {
            if (_reading || _closing) return;
            _retryPreview.Enabled = false;
            try
            {
                await ReleasePreviewAsync(); _previewFailed = false; _failedDefinition = null;
                _retryPreview.Visible = false; await RefreshAsync();
            }
            catch (Exception exception) { if (!IsDisposed) _status.Text = MonitoringUi.ErrorMessage(exception); }
            finally { if (!IsDisposed) _retryPreview.Enabled = true; }
        };
        Controls.Add(_retryPreview);
        SetData(definition, initial);
        _timer.Tick += async (_, _) => await RefreshAsync();
        // Show(owner) does not apply CenterParent to a modeless window.
        Load += (_, _) => { if (Owner is not null) CenterToParent(); };
        Shown += async (_, _) => { _timer.Start(); await RefreshAsync(); };
        FormClosing += async (_, e) =>
        {
            if (_closed) return;
            e.Cancel = true;
            if (_closing) return;
            _closing = true; _timer.Stop(); _lifetime.Cancel();
            try
            {
                if (_refreshDone is { } pending) await pending.Task;
                await ReleasePreviewAsync();
                _closed = true;
                if (!IsDisposed) BeginInvoke(new Action(Close));
            }
            catch (Exception exception) { _status.Text = MonitoringUi.ErrorMessage(exception); _closing = false; }
        };
    }

    internal void SetData(MonitoringTaskDraft definition, IReadOnlyList<MonitoringBatch> batches)
    {
        if (_definition == definition && _lastBatch is not null && _lastBatch == batches.LastOrDefault()) return;
        _definition = definition; _chart.SetData(definition, batches);
        Text = definition.Name + " - " + MonitoringUi.Text("全部点位趋势");
        if (!_points.Items.Cast<object>().OfType<MonitoringPoint>().SequenceEqual(definition.Points)
            || _points.Items.Count == 0)
        {
            _points.Items.Clear();
            _points.Items.Add(MonitoringUi.Text("全部点位"));
            _points.Items.AddRange(definition.Points.Cast<object>().ToArray());
            _points.SelectedIndex = 0;
            _points.Parent?.Invalidate();
        }
        _samples.SetData(definition, batches);
        _lastBatch = batches.LastOrDefault();
        _trendGuide.SetTopic(definition.Points.Count == 0 ? GuideTopic.Monitor :
            _lastBatch?.Samples.Any(s => s.Error is not null || (s.Quality & 0xC0) != 0xC0) == true ? GuideTopic.Trend : null);
        _status.Text = batches.Count == 0 ? MonitoringUi.Text(definition.Points.Count == 0 ? "请先为任务添加点位。" : "查看趋势不会启动任务检测或生成报告。") :
            string.Format(System.Globalization.CultureInfo.CurrentCulture,
                MonitoringUi.Text("最近采样：{0:yyyy-MM-dd HH:mm:ss.fff}；{1} 个点，统一间隔 {2} 秒。"),
                batches[^1].SampledAtUtc.ToLocalTime(), definition.Points.Count, definition.SamplingIntervalSeconds);
    }

    internal async Task RefreshAsync()
    {
        if ((_read is null && PreviewRequested is null) || _reading || IsDisposed || _closing) return;
        _reading = true; _refreshDone = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var token = _lifetime.Token;
        var definition = _currentDefinition?.Invoke() ?? _definition;
        try
        {
            var running = IsTaskRunning?.Invoke() == true;
            if (_previewFailed && !running && definition == _failedDefinition) return;
            if (_previewFailed) { _previewFailed = false; _failedDefinition = null; _retryPreview.Visible = false; }
            IReadOnlyList<MonitoringBatch> batches;
            if (PreviewRequested is not null && definition.Points.Count > 0 && !running)
            {
                if (_preview is null || _previewDefinition != definition)
                {
                    await ReleasePreviewAsync();
                    var candidate = await PreviewRequested(definition, token);
                    if (token.IsCancellationRequested || IsDisposed || _closing)
                    {
                        if (ReleasePreviewRequested is not null) await ReleasePreviewRequested(candidate);
                        else await candidate.DisposeAsync();
                        return;
                    }
                    _preview = candidate; _previewDefinition = definition;
                }
                token.ThrowIfCancellationRequested();
                if (IsTaskRunning?.Invoke() == true)
                { await ReleasePreviewAsync(); batches = _read is null ? [] : await _read(definition.TaskId); }
                else batches = await _preview.ReadAsync();
            }
            else
            {
                await ReleasePreviewAsync();
                batches = _read is null ? [] : await _read(definition.TaskId);
            }
            if (!IsDisposed && !_closing)
            {
                _source.Text = _preview is not null || running ? MonitoringUi.Text("后台采集中") : "";
                if (!_viewPaused) SetData(definition, batches);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (!IsDisposed && !_closing)
            { _source.Text = "";
                _status.Parent!.Visible = true;
                _trendGuide.SetTopic(GuideTopic.Trend);
                _status.Text = MonitoringUi.ErrorMessage(exception); _previewFailed = true; _failedDefinition = definition;
                _retryPreview.Visible = PreviewRequested is not null; }
        }
        finally { _reading = false; _refreshDone.TrySetResult(); }
    }

    private void PauseView()
    {
        if (_viewPaused) return;
        _viewPaused = true;
        UpdatePauseAction();
    }

    private void UpdatePauseAction()
    {
        _state.Text = MonitoringUi.Text(_viewPaused ? "视图已暂停" : "实时更新");
        _state.ForeColor = _viewPaused ? UiTheme.Amber : UiTheme.Success;
        _pause.Text = MonitoringUi.Text(_viewPaused ? "恢复视图" : "暂停视图");
        _source.Visible = _viewPaused && _source.Width >= LogicalToDeviceUnits(110);
        if (!_viewPaused) _chart.ClearInspection();
        var caption = MonitoringUi.Text(_viewPaused ? "继续视图刷新（采集继续）" : "暂停视图刷新（采集继续）");
        _pause.Icon = _viewPaused ? ThemedButtonIcon.Play : ThemedButtonIcon.Pause;
        _pause.AccessibleName = caption;
        _pauseTip.SetToolTip(_pause, caption);
    }

    private async ValueTask ReleasePreviewAsync()
    {
        if (_preview is not { } preview) return;
        _preview = null; _previewDefinition = null;
        if (ReleasePreviewRequested is not null) await ReleasePreviewRequested(preview);
        else await preview.DisposeAsync();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_resourcesDisposed)
        {
            _resourcesDisposed = true; _timer.Dispose(); _components.Dispose(); _lifetime.Cancel();
            _ = ReleasePreviewAsync(); _lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
