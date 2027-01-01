using System.Globalization;
using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

internal sealed class MonitoringTaskEditorDialog : RoundedDialog
{
    private readonly TextBox _name = MainForm.InputTextBox();
    private readonly TextBox _connection = new() { ReadOnly = true, Multiline = true, WordWrap = true, BorderStyle = BorderStyle.None };
    private readonly TextBox _interval = MainForm.InputTextBox();
    private readonly CheckBox _triggerEnabled = new() { AutoSize = true };
    private readonly ComboBox _triggerPoint = new ThemedComboBox();
    private readonly ComboBox _comparison = new ThemedComboBox();
    private readonly TextBox _threshold = MainForm.InputTextBox();
    private readonly TextBox _pre = MainForm.InputTextBox();
    private readonly TextBox _post = MainForm.InputTextBox();
    private readonly TextBox _output = MainForm.InputTextBox();
    private readonly TextSelectableDataGridView _points = MonitoringUi.Grid(("Number", "序号", 58), ("Name", "点位名称", 180), ("ItemId", "ItemID", 340));
    private readonly MonitoringTaskDraft? _existing;
    private readonly Func<MonitoringServer?, CancellationToken, Task<MonitoringPointBrowserSession>>? _browser;
    private readonly CancellationTokenSource _lifetime = new();
    private MonitoringServer? _pointSource;
    private bool _resourcesDisposed;
    private readonly System.ComponentModel.IContainer _components = new System.ComponentModel.Container();
    private readonly TextBox _inputError = new() { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true,
        BorderStyle = BorderStyle.None, ForeColor = UiTheme.Red, BackColor = UiTheme.RedSurface };
    internal MonitoringTaskDraft? Definition { get; private set; }

    internal MonitoringTaskEditorDialog(MonitoringTaskDraft? existing = null, string? connectionSummary = null)
        : this(existing, connectionSummary, null) { }

    internal MonitoringTaskEditorDialog(MonitoringTaskDraft? existing, string? connectionSummary,
        Func<MonitoringServer?, CancellationToken, Task<MonitoringPointBrowserSession>>? browser)
    {
        _existing = existing; _pointSource = existing?.PointSourceServer; _browser = browser;
        Text = MonitoringUi.Text(existing is null ? "新建监测任务" : "配置监测任务");
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96, 96);
        Size = new Size(880, 800); MinimumSize = new Size(700, 580);
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent; Font = UiTheme.BodyFont(); BackColor = UiTheme.Window;
        _connection.Text = connectionSummary ?? MonitoringUi.Text("连接和用户来自配置页及连接测试页，启动时固定本次运行配置。");
        _connection.BackColor = UiTheme.Window;
        _connection.ForeColor = UiTheme.MutedText;
        _connection.Font = UiTheme.CreateFont(9.5F, FontStyle.Regular);
        CopyableMessage.Attach(_connection);
        _comparison.Items.AddRange(["<", "<=", ">", ">=", "="]); _comparison.SelectedIndex = 0;
        _interval.Text = "1"; _pre.Text = _post.Text = "30";
        foreach (var combo in new[] { _triggerPoint, _comparison })
        {
            combo.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            combo.Margin = new Padding(8, 0, 6, 0);
        }
        MonitoringUi.Caption(_triggerEnabled, "启用数值阈值规则（保存不会启动检测）");
        var basic = Fields();
        Row(basic, "任务名称", MainForm.InputShell(_name));
        var connection = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Window, Padding = new Padding(10, 6, 10, 6) };
        _connection.Dock = DockStyle.Fill;
        connection.Controls.Add(_connection);
        Row(basic, "当前连接（只读）", connection, height: 72, multiline: true);
        Row(basic, "采样间隔（秒）", SecondsShell(_interval, "采样间隔必须为 1～3600 秒的整数。"));
        var pointContent = new Panel { Dock = DockStyle.Fill };
        var pointActions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, Padding = new Padding(0, 8, 0, 0), WrapContents = false };
        var add = MonitoringUi.Button("添加点位"); var remove = MonitoringUi.Button("移除点位"); var trigger = MonitoringUi.Button("设为触发点");
        add.Click += async (_, _) =>
        {
            add.Enabled = false;
            try { await AddPointsAsync(); }
            catch (OperationCanceledException) { }
            catch (Exception exception) { if (!IsDisposed) MonitoringUi.Error(this, exception); }
            finally { if (!IsDisposed) add.Enabled = true; }
        };
        _points.Columns.Insert(0, new ThemedCheckBoxColumn { Name = "Selected", HeaderText = " ", Width = 44, MinimumWidth = 44,
            ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable,
            HeaderCell = new DataGridViewColumnHeaderCell { Style = new DataGridViewCellStyle { Padding = Padding.Empty } },
            DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter, Padding = Padding.Empty } });
        _points.Columns["Number"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _points.Columns["ItemId"]!.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
        void UpdateChecks() { remove.Enabled = _points.Rows.Cast<DataGridViewRow>().Any(row => row.Cells["Selected"].Value is true); _points.InvalidateCell(0, -1); }
        void Toggle(int row) { if (row < 0) return; var cell = _points.Rows[row].Cells["Selected"]; cell.Value = cell.Value is not true; UpdateChecks(); }
        _points.CellClick += (_, e) => { if (e.ColumnIndex == 0) Toggle(e.RowIndex); };
        _points.KeyDown += (_, e) =>
        { if (e.KeyCode == Keys.Space && _points.CurrentCell?.ColumnIndex == 0) { Toggle(_points.CurrentCell.RowIndex); e.Handled = true; e.SuppressKeyPress = true; } };
        _points.ColumnHeaderMouseClick += (_, e) =>
        {
            if (e.ColumnIndex != 0 || e.Button != MouseButtons.Left) return;
            var check = _points.Rows.Cast<DataGridViewRow>().Any(row => row.Cells["Selected"].Value is not true);
            foreach (DataGridViewRow row in _points.Rows) row.Cells["Selected"].Value = check;
            UpdateChecks();
        };
        _points.CellPainting += (_, e) =>
        {
            if (e.ColumnIndex != 0 || e.RowIndex != -1 || e.Graphics is null) return;
            e.Paint(e.ClipBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border);
            var count = _points.Rows.Cast<DataGridViewRow>().Count(row => row.Cells["Selected"].Value is true);
            var state = count == 0 ? System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedNormal
                : count == _points.Rows.Count ? System.Windows.Forms.VisualStyles.CheckBoxState.CheckedNormal
                : System.Windows.Forms.VisualStyles.CheckBoxState.MixedNormal;
            var size = CheckBoxRenderer.GetGlyphSize(e.Graphics, state);
            CheckBoxRenderer.DrawCheckBox(e.Graphics, new Point(e.CellBounds.Left + (e.CellBounds.Width - size.Width) / 2,
                e.CellBounds.Top + (e.CellBounds.Height - size.Height) / 2), state); e.Handled = true;
        };
        remove.Enabled = false;
        remove.Click += (_, _) =>
        {
            foreach (var row in _points.Rows.Cast<DataGridViewRow>().Where(row => row.Cells["Selected"].Value is true).ToArray())
                _points.Rows.Remove(row);
            for (var index = 0; index < _points.Rows.Count; index++) _points.Rows[index].Cells["Number"].Value = index + 1;
            RefreshTriggerPoints(); UpdateChecks();
        };
        trigger.Click += (_, _) =>
        {
            RefreshTriggerPoints();
            if (_points.CurrentRow?.Cells["ItemId"].Value is string id)
            { _triggerPoint.SelectedItem = id; _triggerEnabled.Checked = true; }
        };
        add.Margin = remove.Margin = new Padding(0, 0, 10, 0);
        trigger.Margin = Padding.Empty;
        pointActions.Controls.AddRange([add, remove, trigger]);
        pointContent.Controls.Add(SlimDataGridViewHost.Create(_points)); pointContent.Controls.Add(pointActions);
        var rules = Fields();
        Row(rules, "触发规则", _triggerEnabled);
        Row(rules, "触发点 ItemID", MainForm.InputShell(_triggerPoint));
        Row(rules, "比较条件", MainForm.InputShell(_comparison));
        Row(rules, "数值阈值", MainForm.InputShell(_threshold));
        Row(rules, "触发前时长（秒）", SecondsShell(_pre, "触发前时长必须为 0～60 秒的整数；0 表示不记录前段。"));
        Row(rules, "触发后时长（秒）", SecondsShell(_post, "触发后时长必须为 0～60 秒的整数；0 表示不继续记录后段。"));
        var browse = MonitoringUi.Button("浏览目录…");
        browse.Click += (_, _) => { using var picker = new FolderBrowserDialog(); if (picker.ShowDialog(this) == DialogResult.OK) _output.Text = picker.SelectedPath; };
        var outputRow = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill };
        outputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); outputRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        outputRow.Controls.Add(MainForm.InputShell(_output), 0, 0); outputRow.Controls.Add(browse, 1, 0);
        Row(rules, "报告输出目录", outputRow);
        // The nested row already gives its children margins; do not subtract them twice.
        outputRow.Margin = Padding.Empty;
        var basicSection = MainForm.Section(() => MonitoringUi.Text("任务配置"), basic, icon: AppIcon.Settings);
        var pointsSection = MainForm.Section(() => MonitoringUi.Text("全部点位（0–64，启动至少 1 个）"), pointContent, icon: AppIcon.List);
        var rulesSection = MainForm.Section(() => MonitoringUi.Text("触发与报告（可稍后配置）"), rules, icon: AppIcon.Chart);
        var content = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 3 };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, FieldSectionHeight(basic, basicSection)));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 260));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, FieldSectionHeight(rules, rulesSection)));
        content.Controls.Add(basicSection, 0, 0);
        content.Controls.Add(pointsSection, 0, 1);
        content.Controls.Add(rulesSection, 0, 2);
        foreach (Control card in content.Controls) card.Margin = new Padding(0, 0, 0, 12);
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 14, 20, 8) };
        scroll.Controls.Add(content);
        var save = MainForm.ActionButton(() => MonitoringUi.Text("保存"), primary: true);
        var cancel = MonitoringUi.Button("取消"); cancel.DialogResult = DialogResult.Cancel;
        save.Click += (_, _) => Save();
        var actions = new DialogFooter(save, cancel);
        var header = new DialogHeader(Text, AppIcon.Clipboard) { Dock = DockStyle.Top };
        _inputError.Font = UiTheme.BodyFont(); CopyableMessage.Attach(_inputError);
        var errors = new Panel
        {
            Dock = DockStyle.Bottom, Padding = new Padding(20, 8, 20, 8), BackColor = UiTheme.RedSurface
        };
        errors.Controls.Add(_inputError);
        var inputGuide = new GuideLink("TaskInputGuide") { Dock = DockStyle.Right, TextAlign = ContentAlignment.MiddleCenter };
        inputGuide.SetTopic(GuideTopic.TaskInput);
        errors.Controls.Add(inputGuide);
        Controls.Add(scroll); Controls.Add(errors); Controls.Add(actions); Controls.Add(header);
        AcceptButton = save; CancelButton = cancel;
        _triggerEnabled.CheckedChanged += (_, _) => UpdateRuleFields();
        if (existing is not null)
        {
            _name.Text = existing.Name;
            foreach (var point in existing.Points) _points.Rows.Add(false, _points.Rows.Count + 1, point.Name, point.ItemId);
            _interval.Text = existing.SamplingIntervalSeconds.ToString(CultureInfo.InvariantCulture); _pre.Text = existing.PreTriggerSeconds.ToString(CultureInfo.InvariantCulture);
            _post.Text = existing.PostTriggerSeconds.ToString(CultureInfo.InvariantCulture); _output.Text = existing.OutputDirectory;
            RefreshTriggerPoints();
            if (existing.Trigger is { } rule)
            {
                _triggerEnabled.Checked = rule.Enabled; _triggerPoint.SelectedItem = rule.ItemId;
                _comparison.SelectedIndex = (int)rule.Comparison;
                _threshold.Text = rule.Threshold?.ToString("R", CultureInfo.InvariantCulture) ?? "";
            }
        }
        UpdateRuleFields();
        void ValidateInputs()
        {
            var failures = new List<string>();
            foreach (var field in new[] { (_interval, "采样间隔", 1, 3600), (_pre, "触发前时长", 0, 60), (_post, "触发后时长", 0, 60) })
                if (!int.TryParse(field.Item1.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                    || value < field.Item3 || value > field.Item4)
                    failures.Add($"{MonitoringUi.Text(field.Item2)}: {MonitoringUi.Text("请输入范围内的整数（秒）")}: {field.Item3}～{field.Item4}");
            if (ReadThreshold(_threshold.Text, out _) is { } error) failures.Add(error);
            _inputError.Text = string.Join(Environment.NewLine, failures);
            errors.Visible = failures.Count > 0;
            if (failures.Count > 0) errors.Height = errors.Padding.Vertical + failures.Count * _inputError.Font.Height + 4;
            save.Enabled = failures.Count == 0;
        }
        foreach (var field in new[] { _interval, _pre, _post, _threshold }) field.TextChanged += (_, _) => ValidateInputs();
        ValidateInputs();
        FormClosing += (_, _) => _lifetime.Cancel();
    }

    private static float FieldSectionHeight(TableLayoutPanel fields, Control section) =>
        fields.RowStyles.Cast<RowStyle>().Sum(row => row.Height) + section.Padding.Vertical + 12;

    private static TableLayoutPanel Fields()
    {
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); return panel;
    }
    private static void Row(TableLayoutPanel panel, string title, Control control, int height = 40, bool multiline = false)
    {
        var row = panel.RowCount++; panel.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        panel.Controls.Add(MonitoringUi.Caption(new Label
        {
            Dock = DockStyle.Fill, Margin = new Padding(3, multiline ? 3 + control.Padding.Top : 3, 3, 3),
            TextAlign = multiline ? ContentAlignment.TopLeft : ContentAlignment.MiddleLeft,
            ForeColor = UiTheme.MutedText
        }, title), 0, row);
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right; control.Margin = new Padding(0, 3, 0, 3);
        if (multiline) control.Dock = DockStyle.Fill;
        panel.Controls.Add(control, 1, row);
    }
    private void UpdateRuleFields() => _triggerPoint.Enabled = _comparison.Enabled = _threshold.Enabled = _triggerEnabled.Checked;

    private Control SecondsShell(TextBox input, string hint)
    {
        var icon = new HelpHintIcon { Anchor = AnchorStyles.None, Margin = Padding.Empty,
            AccessibleName = MonitoringUi.Text(hint), AccessibleDescription = MonitoringUi.Text(hint) };
        var tip = new ThemedToolTip(_components); tip.SetToolTip(icon, MonitoringUi.Text(hint));
        input.AccessibleDescription = MonitoringUi.Text(hint);
        return MainForm.InputShell(input, icon);
    }

    private static int ReadSeconds(TextBox input, string name, int minimum, int maximum)
    {
        if (int.TryParse(input.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            && value >= minimum && value <= maximum) return value;
        input.Focus(); input.SelectAll();
        throw new ArgumentException($"{MonitoringUi.Text(name)}: {MonitoringUi.Text("请输入范围内的整数（秒）")}: {minimum}～{maximum}");
    }

    private async Task AddPointsAsync()
    {
        if (_browser is null) throw new InvalidOperationException(MonitoringUi.Text("请先在连接测试页成功连接 OPC 服务器，再添加点位。"));
        if (_points.Rows.Count >= 64) throw new InvalidOperationException(MonitoringUi.Text("任务最多包含 64 个点位，请先移除部分点位。"));
        var session = await _browser(_pointSource, _lifetime.Token);
        _lifetime.Token.ThrowIfCancellationRequested();
        if (_pointSource is not null && _pointSource.Identity != session.Server.Identity)
            throw new ArgumentException("The connected server differs from this task.", "PointSourceServer");
        var existing = _points.Rows.Cast<DataGridViewRow>().Select(row =>
            new MonitoringPoint(Convert.ToString(row.Cells["Name"].Value)!, Convert.ToString(row.Cells["ItemId"].Value)!)).ToArray();
        using var dialog = new MonitoringPointPickerDialog(session, existing, 64 - existing.Length);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        foreach (var point in dialog.SelectedPoints)
            if (!_points.Rows.Cast<DataGridViewRow>().Any(row => Equals(row.Cells["ItemId"].Value, point.ItemId)))
                _points.Rows.Add(false, _points.Rows.Count + 1, point.Name, point.ItemId);
        if (dialog.SelectedPoints.Count > 0) _pointSource = session.Server;
        RefreshTriggerPoints();
    }
    private void RefreshTriggerPoints()
    {
        var selected = _triggerPoint.SelectedItem as string; _triggerPoint.Items.Clear();
        foreach (DataGridViewRow row in _points.Rows) _triggerPoint.Items.Add(Convert.ToString(row.Cells["ItemId"].Value)!);
        if (selected is not null && _triggerPoint.Items.Contains(selected)) _triggerPoint.SelectedItem = selected;
    }
    private static string? ReadThreshold(string text, out double? threshold)
    {
        threshold = null;
        if (string.IsNullOrWhiteSpace(text)) return null;
        var culture = CultureInfo.InvariantCulture;
        if (!double.TryParse(text, NumberStyles.Float, culture, out var number))
        {
            culture = CultureInfo.CurrentCulture;
            if (!double.TryParse(text, NumberStyles.Float, culture, out number))
                return MonitoringUi.Text("请先填写有效的数值阈值。");
        }
        if (!double.IsFinite(number)) return MonitoringUi.Text("请先填写有效的数值阈值。");

        // Task files store the threshold as a double. Reject silent changes to the entered value.
        if (decimal.TryParse(text, NumberStyles.Float, culture, out var entered)
            && (!decimal.TryParse(number.ToString("R", CultureInfo.InvariantCulture),
                    NumberStyles.Float, CultureInfo.InvariantCulture, out var saved) || entered != saved))
            return MonitoringUi.Text("此阈值无法精确保存，请减少有效数字。");
        threshold = number;
        return null;
    }

    private void Save()
    {
        MonitoringUi.Try(this, () =>
        {
            var points = _points.Rows.Cast<DataGridViewRow>().Select(row =>
                new MonitoringPoint(Convert.ToString(row.Cells["Name"].Value)!, Convert.ToString(row.Cells["ItemId"].Value)!)).ToArray();
            if (ReadThreshold(_threshold.Text, out var threshold) is { } error)
                throw new ArgumentException(error);
            var draft = new MonitoringTaskDraft(_existing?.TaskId ?? Guid.NewGuid(), _name.Text.Trim(), points,
                ReadSeconds(_interval, "采样间隔", 1, 3600), new(_triggerEnabled.Checked, _triggerPoint.SelectedItem as string,
                    (NumericComparison)_comparison.SelectedIndex, threshold), ReadSeconds(_pre, "触发前时长", 0, 60), ReadSeconds(_post, "触发后时长", 0, 60),
                _output.Text.Trim(), _existing?.CreatedAtUtc ?? DateTimeOffset.UtcNow,
                points.Length == 0 ? null : _pointSource);
            MonitoringValidation.ValidateDraft(draft, []); Definition = draft; DialogResult = DialogResult.OK;
        });
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing && !_resourcesDisposed)
        { _resourcesDisposed = true; _lifetime.Cancel(); _lifetime.Dispose(); _components.Dispose(); }
        base.Dispose(disposing);
    }
}
