using System.Globalization;
using System.Text;
using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

// Keep a row per client read, even when two rounds have the same OPC timestamp.
internal sealed class MonitoringSampleGrid : DataGridView
{
    private readonly ThemedComboBox _date = new() { Name = "SampleDate" };
    private readonly TextBox _search = new() { Name = "SampleSearch", Anchor = AnchorStyles.Left | AnchorStyles.Right,
        Margin = new Padding(10, 0, 4, 0) };
    private readonly CheckBox _headers = new() { Name = "IncludeSampleHeaders", Checked = true, AutoSize = true };
    private readonly ThemedButton _copy = new() { Icon = ThemedButtonIcon.Copy, Name = "CopySamples" };
    private readonly ThemedButton _export = new() { Icon = ThemedButtonIcon.Document, Name = "ExportSamples" };
    private readonly Label _selection = new() { AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill };
    private readonly GuideLink _sampleGuide = new("SampleGuide") { Dock = DockStyle.Right, TextAlign = ContentAlignment.MiddleCenter };
    private readonly Label _count = new() { TextAlign = ContentAlignment.MiddleRight, Dock = DockStyle.Right, ForeColor = UiTheme.MutedText };
    private readonly TextBox _detail = new() { ReadOnly = true, Multiline = true, BorderStyle = BorderStyle.None,
        Dock = DockStyle.Fill, BackColor = UiTheme.SurfaceRaised, ForeColor = UiTheme.Text, ScrollBars = ScrollBars.Vertical };
    private readonly ToolTip _tip = new();
    private MonitoringTaskDraft? _definition;
    private MonitoringBatch[] _history = [];
    private MonitoringBatch[] _visible = [];
    private int _firstCount;
    private bool _updating;
    private const int FirstPoint = 1;
    internal event Action? Inspecting;

    internal MonitoringSampleGrid()
    {
        Name = "SampleMatrix";
        DoubleBuffered = true;
        Dock = DockStyle.Fill;
        ReadOnly = MultiSelect = true;
        UiTheme.StyleGrid(this, fullRowSelection: false);
        CellBorderStyle = DataGridViewCellBorderStyle.Single;
        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        ColumnHeadersHeight = 44;
        RowTemplate.Height = 42;
        ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        Font = DefaultCellStyle.Font = UiTheme.CreateFont(11.25F);
        ColumnHeadersDefaultCellStyle.Font = UiTheme.CreateFont(11F);
        ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
        Columns.Add(new DataGridViewTextBoxColumn { Name = "SampledAt", Frozen = true, Width = LogicalToDeviceUnits(232),
            DividerWidth = 1, SortMode = DataGridViewColumnSortMode.NotSortable });
        var menu = new ContextMenuStrip { ShowImageMargin = false, Font = UiTheme.BodyFont() };
        var copy = menu.Items.Add("", null, (_, _) => CopyValues());
        var details = menu.Items.Add("", null, (_, _) => MonitoringUi.Try(this, () =>
        {
            if (_detail.TextLength > 0) Clipboard.SetText(_detail.Text);
        }));
        ContextMenuStrip = menu;
        UiTheme.StyleTextBox(_search);
        UiTheme.StyleButton(_copy, primary: true);
        UiTheme.StyleButton(_export);
        _copy.Click += (_, _) => CopyValues();
        _export.Click += (_, _) => MonitoringUi.Try(this, Export);
        _date.SelectedIndexChanged += (_, _) => { if (!_updating) { Inspecting?.Invoke(); Render(); } };
        _search.TextChanged += (_, _) => Render();
        Scroll += (_, e) =>
        {
            if (!_updating && e.Type != ScrollEventType.EndScroll && ContainsFocus) Inspecting?.Invoke();
        };
        SelectionChanged += (_, _) => { if (!_updating) DescribeSelection(); };
        CurrentCellChanged += (_, _) => { if (!_updating) DescribeCell(); };
        CellMouseDown += (_, e) =>
        {
            if (_updating || e.RowIndex < 0 || e.ColumnIndex < 0) return;
            Inspecting?.Invoke();
            if (e.Button == MouseButtons.Right && !this[e.ColumnIndex, e.RowIndex].Selected)
                CurrentCell = this[e.ColumnIndex, e.RowIndex];
        };
        KeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Space or Keys.Home or Keys.End || e.Control)
                Inspecting?.Invoke();
        };
        UiBindings.BindAction(this, "SampleMatrixLabels", () =>
        {
            Columns[0].HeaderText = T("时间");
            _date.AccessibleName = T("客户端采样时间");
            _search.PlaceholderText = _search.AccessibleName = T("搜索点位或 ItemID");
            _headers.Text = T("包含表头");
            _copy.Text = copy.Text = T("复制选区");
            details.Text = T("复制采样详情");
            _export.Text = T("导出 CSV");
            _tip.SetToolTip(_export, T("导出当前日期和搜索结果中的全部数据"));
            Render();
        });
    }

    private static string T(string key) => MonitoringUi.Text(key);

    internal Control BuildView()
    {
        var view = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Surface };
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 68, ColumnCount = 5, RowCount = 1, Padding = new Padding(0, 4, 0, 6) };
        foreach (var width in new[] { 136, 0, 100, 154, 140 })
            bar.ColumnStyles.Add(width == 0 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.Absolute, width));
        _date.Anchor = _headers.Anchor = _copy.Anchor = _export.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _copy.AutoSize = _export.AutoSize = false;
        _copy.MinimumSize = _export.MinimumSize = Size.Empty;
        _copy.Height = _export.Height = 36;
        var search = MainForm.InputShell(_search, new AppIconControl(AppIcon.Search, UiTheme.MutedText, 16) { Dock = DockStyle.Fill });
        bar.Controls.AddRange([_date, search, _headers, _copy, _export]);
        var summary = new Panel { Dock = DockStyle.Bottom, Height = 54 };
        summary.Controls.Add(_selection);
        summary.Controls.Add(_sampleGuide);
        summary.Controls.Add(_count);
        _selection.Font = _detail.Font = UiTheme.CreateFont(10.25F);
        var detail = new Panel { Dock = DockStyle.Bottom, Height = 54, Padding = new Padding(10, 6, 6, 4), BackColor = UiTheme.SurfaceRaised };
        detail.Controls.Add(_detail);
        CopyableMessage.Attach(_detail);
        view.Controls.Add(this);
        view.Controls.Add(summary);
        view.Controls.Add(detail);
        view.Controls.Add(bar);
        void Fit()
        {
            var compact = bar.Width < LogicalToDeviceUnits(930);
            bar.ColumnStyles[3].Width = LogicalToDeviceUnits(compact ? 135 : 158);
            bar.ColumnStyles[4].Width = LogicalToDeviceUnits(compact ? 120 : 140);
            _count.Width = LogicalToDeviceUnits(225);
        }
        bar.SizeChanged += (_, _) => Fit();
        Fit();
        return view;
    }

    internal void SetData(MonitoringTaskDraft definition, IReadOnlyList<MonitoringBatch> batches)
    {
        _definition = definition;
        var newest = batches.OrderByDescending(b => b.SampledAtUtc).ThenByDescending(b => b.RoundId);
        var history = new List<MonitoringBatch>();
        var remaining = 1000;
        foreach (var batch in newest)
        {
            if (remaining == 0) break;
            history.Add(batch);
            _firstCount = Math.Min(remaining, batch.Samples.Count);
            remaining -= Math.Max(1, _firstCount);
        }
        history.Reverse();
        _history = history.ToArray();
        var dates = _history.Select(b => Local(b)[..10]).Distinct().ToArray();
        _updating = true;
        try
        {
            if (!_date.Items.Cast<string>().SequenceEqual(dates))
            {
                _date.Items.Clear();
                _date.Items.AddRange(dates);
            }
            _date.SelectedIndex = dates.Length - 1;
        }
        finally { _updating = false; }
        Render();
    }

    private static string Local(MonitoringBatch batch) =>
        batch.SampledAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);

    private void Render()
    {
        if (_definition is null) return;
        var term = _search.Text.Trim();
        var points = _definition.Points.Where(p => p.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
            || p.ItemId.Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray();
        _visible = _history.Where(b => Local(b)[..10] == _date.Text).ToArray();
        _updating = true;
        SuspendLayout();
        try
        {
            Rows.Clear();
            var target = FirstPoint + points.Length;
            while (Columns.Count > target) Columns.RemoveAt(Columns.Count - 1);
            if (Columns.Count < target)
            {
                var added = Enumerable.Range(Columns.Count, target - Columns.Count).Select(_ => new DataGridViewTextBoxColumn
                {
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                    SortMode = DataGridViewColumnSortMode.NotSortable,
                    DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleCenter, NullValue = "—" },
                    HeaderCell = { Style = { Alignment = DataGridViewContentAlignment.MiddleCenter } }
                }).ToArray();
                Columns.AddRange(added);
            }
            for (var i = 0; i < points.Length; i++)
            {
                var point = points[i];
                var column = Columns[FirstPoint + i];
                var header = point.Name == point.ItemId ? point.Name : $"{point.Name} ({point.ItemId})";
                if (column.HeaderText == header) continue;
                column.HeaderText = column.ToolTipText = header;
                column.MinimumWidth = Math.Clamp(column.GetPreferredWidth(DataGridViewAutoSizeColumnMode.ColumnHeader, true),
                    LogicalToDeviceUnits(180), LogicalToDeviceUnits(300));
            }
            RowCount = points.Length == 0 ? 0 : _visible.Length;
            for (var row = 0; row < RowCount; row++)
            {
                var batch = _visible[row];
                var stamp = Local(batch);
                this[0, row].Value = stamp;
                var samples = batch.Samples.ToDictionary(s => s.ItemId, StringComparer.Ordinal);
                var limited = batch == _history[0] && _firstCount < batch.Samples.Count;
                for (var i = 0; i < points.Length; i++)
                {
                    var cell = this[FirstPoint + i, row];
                    samples.TryGetValue(points[i].ItemId, out var sample);
                    var outside = limited && sample is not null && !batch.Samples.Take(_firstCount).Contains(sample);
                    if (outside) sample = null;
                    var error = outside ? T("超出显示范围") : sample switch
                    {
                        null => T("缺失采样"),
                        { Error.Length: > 0 } => sample.Error,
                        _ when (sample.Quality & 0xC0) != 0xC0 => T("质量无效"),
                        _ => ""
                    };
                    cell.Value = error.Length == 0 ? sample!.DisplayValue : null;
                    if (error.Length > 0)
                    {
                        cell.Style.BackColor = cell.Style.SelectionBackColor = outside ? UiTheme.Disabled : UiTheme.RedSurface;
                        cell.Style.ForeColor = cell.Style.SelectionForeColor = outside ? UiTheme.MutedText : UiTheme.Red;
                    }
                    var opc = sample?.OpcTimestamp?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) ?? "—";
                    var quality = sample is null ? "—" : $"0x{sample.Quality:X4}";
                    cell.ToolTipText = $"{Columns[cell.ColumnIndex].HeaderText}   |   {T("客户端采样时间")} {stamp}   |   {T("OPC 时间")} {opc}   |   {T("质量码")} {quality}"
                        + (error.Length == 0 ? "" : $"   |   {error}")
                        + (sample is { IsUsable: false, DisplayValue.Length: > 0 } ? $"   |   {T("原始值")} {sample.DisplayValue}" : "");
                }
            }
            CurrentCell = null;
            ScrollToLatest();
            _count.Text = string.Format(T("{0} 个点位   |   采样间隔 {1} 秒"), points.Length, _definition.SamplingIntervalSeconds);
        }
        finally { ResumeLayout(); _updating = false; }
        DescribeSelection();
        DescribeCell();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible && CurrentCell?.ColumnIndex is null or < FirstPoint) ScrollToLatest();
    }

    private void ScrollToLatest()
    {
        if (RowCount == 0 || !Visible || !IsHandleCreated || ClientSize.Height <= ColumnHeadersHeight) return;
        var pageSize = Math.Max(1, DisplayedRowCount(false));
        FirstDisplayedScrollingRowIndex = Math.Max(0, RowCount - pageSize);
    }

    internal bool Locate(MonitoringBatch batch)
    {
        if (!_history.Contains(batch)) return false;
        _search.Clear();
        _date.SelectedItem = Local(batch)[..10];
        var index = Array.IndexOf(_visible, batch);
        if (index < 0 || RowCount == 0) return false;
        CurrentCell = this[FirstPoint, index];
        foreach (DataGridViewCell cell in Rows[index].Cells) cell.Selected = true;
        Focus();
        return true;
    }

    private void DescribeCell()
    {
        _detail.ForeColor = CurrentCell?.HasStyle == true && CurrentCell.Style.ForeColor == UiTheme.Red ? UiTheme.Red : UiTheme.Text;
        _sampleGuide.SetTopic(_detail.ForeColor == UiTheme.Red ? GuideTopic.Trend : null);
        _detail.Text = CurrentCell is { ColumnIndex: >= FirstPoint } cell ? cell.ToolTipText : "";
        _detail.SelectionStart = 0;
    }

    private void DescribeSelection()
    {
        var cells = SelectedCells.Cast<DataGridViewCell>().Where(c => c.ColumnIndex >= FirstPoint && c.RowIndex >= 0).ToArray();
        _copy.Enabled = SelectedCells.Count > 0;
        _export.Enabled = RowCount > 0;
        var valid = cells.Count(c => c.Value is not null);
        _selection.Text = cells.Length == 0 ? T(_visible.Length == 0 ? "暂无采样数据" : RowCount == 0 ? "未找到匹配点位" : "未选择采样值")
            : string.Format(T("已选 {0} 个点位 × {1} 个时刻"), cells.Select(c => c.ColumnIndex).Distinct().Count(),
                cells.Select(c => c.RowIndex).Distinct().Count())
                + "    |    " + string.Format(T("有效值 {0}"), valid)
                + (cells.Length == valid ? "" : "    |    " + string.Format(T("异常 {0}"), cells.Length - valid));
        Invalidate();
    }

    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        base.OnCellPainting(e);
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.Graphics is null) return;
        var cell = this[e.ColumnIndex, e.RowIndex];
        if (!cell.Selected && cell.Value is not null) return;
        e.Paint(e.ClipBounds, e.PaintParts & ~DataGridViewPaintParts.Focus);
        e.Handled = true;
        var b = e.CellBounds;
        if (cell.Value is null && cell.Style.ForeColor == UiTheme.Red)
            AppIcons.Draw(e.Graphics, AppIcon.Warning, new Rectangle(b.Left + b.Width / 2 - LogicalToDeviceUnits(32),
                b.Top, LogicalToDeviceUnits(22), b.Height), UiTheme.Red, 16);
        if (!cell.Selected) return;
        using var pen = new Pen(UiTheme.Accent, LogicalToDeviceUnits(2));
        bool Selected(int x, int y) => x >= 0 && y >= 0 && x < ColumnCount && y < RowCount && this[x, y].Selected;
        var col = e.ColumnIndex;
        var row = e.RowIndex;
        var right = b.Right - 1;
        var bottom = b.Bottom - 1;
        if (!Selected(col - 1, row)) e.Graphics.DrawLine(pen, b.Left + 1, b.Top, b.Left + 1, bottom);
        if (!Selected(col + 1, row)) e.Graphics.DrawLine(pen, right, b.Top, right, bottom);
        if (!Selected(col, row - 1)) e.Graphics.DrawLine(pen, b.Left, b.Top + 1, right, b.Top + 1);
        if (!Selected(col, row + 1)) e.Graphics.DrawLine(pen, b.Left, bottom, right, bottom);
    }

    public override DataObject? GetClipboardContent()
    {
        if (SelectedCells.Count == 0) return null;
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, Serialize(selectionOnly: true, _headers.Checked));
        return data;
    }

    private void CopyValues() => MonitoringUi.Try(this, () =>
    {
        if (GetClipboardContent() is not { } data) return;
        Clipboard.SetDataObject(data, true);
        DescribeSelection();
        _selection.Text = T("已复制") + "    " + _selection.Text;
    });

    internal string BuildCsv() => Serialize(selectionOnly: false, headers: true) + "\r\n";

    private string Serialize(bool selectionOnly, bool headers)
    {
        var cells = selectionOnly ? SelectedCells.Cast<DataGridViewCell>().ToArray() : [];
        var rows = selectionOnly ? cells.Select(c => c.RowIndex).Distinct().Order() : Enumerable.Range(0, RowCount);
        var columns = selectionOnly ? cells.Select(c => c.ColumnIndex).Distinct().Order().ToArray() : Enumerable.Range(0, ColumnCount).ToArray();
        if (headers) columns = [0, .. columns.Where(c => c >= FirstPoint)];
        string Escape(string value)
        {
            // Preserve numeric signs, but don't let tag names or string values become spreadsheet formulas.
            if (value.TrimStart() is [('=' or '+' or '-' or '@'), ..]
                && !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) value = "'" + value;
            return selectionOnly ? value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ') : MonitoringCsvReport.Escape(value);
        }
        var lines = new List<string>();
        void Add(IEnumerable<string> fields) => lines.Add(string.Join(selectionOnly ? "\t" : ",", fields.Select(Escape)));
        if (headers) Add(columns.Select(c => Columns[c].HeaderText));
        foreach (var row in rows)
            Add(columns.Select(c => !selectionOnly || (headers && c < FirstPoint) || this[c, row].Selected
                ? Convert.ToString(this[c, row].Value) ?? "" : ""));
        return string.Join("\r\n", lines);
    }

    private void Export()
    {
        using var dialog = new SaveFileDialog
        {
            Title = T("导出当前日期和搜索结果中的全部数据"), Filter = "CSV (*.csv)|*.csv",
            FileName = $"DComEasy-{_date.Text}.csv", DefaultExt = "csv"
        };
        var csv = BuildCsv();
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        File.WriteAllText(dialog.FileName, csv, new UTF8Encoding(true));
        _selection.Text = T("已导出") + "    " + dialog.FileName;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tip.Dispose();
            ContextMenuStrip?.Dispose();
        }
        base.Dispose(disposing);
    }
}
