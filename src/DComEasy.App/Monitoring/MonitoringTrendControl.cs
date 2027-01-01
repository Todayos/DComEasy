using DComEasy.Core.Localization;
using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

public sealed record MonitoringTrendSeries(
    string Name,
    string ItemId,
    Color Color,
    DateTimeOffset RangeStartUtc,
    DateTimeOffset RangeEndUtc,
    IReadOnlyList<IReadOnlyList<MonitoringTrendPoint>> Segments,
    IReadOnlyList<DateTimeOffset> GapsUtc);

public sealed class MonitoringTrendControl : ScrollableControl
{

    public IReadOnlyList<MonitoringTrendSeries> Series { get; private set; } = [];
    public DateTimeOffset RangeStartUtc { get; private set; }
    public DateTimeOffset RangeEndUtc { get; private set; }
    public TimeSpan VisibleWindow { get; private set; } = TimeSpan.FromMinutes(1);
    private MonitoringTaskDraft? _sourceDefinition;
    private IReadOnlyList<MonitoringBatch> _sourceBatches = [];
    private int _interval;
    private bool _hasData;
    private NumericTriggerRule? _rule;
    private IReadOnlyList<MonitoringBatch> _hoverBatches = [];
    private IReadOnlyList<Dictionary<string, MonitoringSample>> _hoverSamples = [];
    private IReadOnlyList<MonitoringPoint> _hoverPoints = [];
    private string? _filter;
    private int _hover = -1;
    private int _pinned = -1;
    private int _tipOffset;
    private Rectangle _detailsLink;
    private static readonly Color[] Palette =
    [
        UiTheme.Accent, Color.FromArgb(0, 158, 125), Color.FromArgb(132, 54, 221),
        Color.FromArgb(193, 62, 120), Color.FromArgb(18, 139, 190), Color.FromArgb(143, 116, 30)
    ];
    internal event Action? Inspecting;
    internal event Action<MonitoringBatch>? DetailsRequested;
    private readonly ToolTip _sampleTip = new() { ShowAlways = true };

    public MonitoringTrendControl()
    {
        DoubleBuffered = true;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        Font = UiTheme.CreateFont(10.5F);
        Dock = DockStyle.Fill;
        AutoScroll = true;
        _sampleTip.OwnerDraw = true;
        _sampleTip.Popup += (_, e) =>
        {
            var area = Screen.FromControl(this).WorkingArea;
            e.ToolTipSize = SampleTipSize(area.Width, Math.Min(area.Height, Height));
        };
        _sampleTip.Draw += (_, e) => DrawSampleTip(e.Graphics, e.Bounds, e.ToolTipText ?? string.Empty);
        MouseMove += ShowSample;
        MouseWheel += (_, e) =>
        {
            if (_pinned < 0) return;
            var rows = SampleTipRows(PlotBounds(0).Height - 36);
            _tipOffset = Math.Clamp(_tipOffset - Math.Sign(e.Delta) * 3, 0, Math.Max(0, Series.Count - rows));
            Invalidate();
        };
        MouseLeave += (_, _) => { _hover = -1; _sampleTip.Hide(this); Invalidate(); };
        MouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (_pinned >= 0 && _detailsLink.Contains(e.Location))
            {
                DetailsRequested?.Invoke(_hoverBatches[_pinned]);
                return;
            }
            var bounds = PlotBounds(0);
            if (!InPlot(bounds, e.Location) || _hoverBatches.Count == 0) { ClearInspection(); return; }
            var target = RangeStartUtc.AddTicks((long)((RangeEndUtc - RangeStartUtc).Ticks * ((e.X - bounds.Left) / (double)bounds.Width)));
            Focus();
            _tipOffset = 0;
            _pinned = Enumerable.Range(0, _hoverBatches.Count)
                .MinBy(i => Math.Abs((_hoverBatches[i].SampledAtUtc - target).Ticks));
            _sampleTip.Hide(this);
            _sampleTip.SetToolTip(this, null);
            Inspecting?.Invoke();
            Invalidate();
        };
    }

    internal void ClearInspection()
    {
        _pinned = _hover = -1;
        _tipOffset = 0;
        _detailsLink = Rectangle.Empty;
        Cursor = Cursors.Default;
        _sampleTip.SetToolTip(this, null);
        Invalidate();
    }

    internal void Filter(string? itemId)
    {
        _filter = itemId;
        if (_sourceDefinition is not null) RebuildVisibleSeries();
    }

    public void SetData(MonitoringTaskDefinition definition, IReadOnlyList<MonitoringBatch> batches)
        => SetData(MonitoringTaskDraft.FromDefinition(definition), batches);

    public void SetData(MonitoringTaskDraft definition, IReadOnlyList<MonitoringBatch> batches)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(batches);
        _sourceDefinition = definition;
        _sourceBatches = batches.OrderBy(batch => batch.SampledAtUtc).ThenBy(batch => batch.RoundId).ToArray();
        RebuildVisibleSeries();
    }

    public void SetVisibleWindow(TimeSpan window)
    {
        if (window < TimeSpan.FromMinutes(1) || window > TimeSpan.FromMinutes(5))
            throw new ArgumentOutOfRangeException(nameof(window));
        if (VisibleWindow == window) return;
        VisibleWindow = window;
        if (_sourceDefinition is not null) RebuildVisibleSeries();
    }

    private void RebuildVisibleSeries()
    {
        ClearInspection();
        var definition = _sourceDefinition!;
        var latest = _sourceBatches.LastOrDefault()?.SampledAtUtc ?? DateTimeOffset.UtcNow;
        var cutoff = latest - VisibleWindow;
        var ordered = _sourceBatches.Where(batch => batch.SampledAtUtc >= cutoff).ToArray();
        _hasData = ordered.Length > 0; _interval = definition.SamplingIntervalSeconds;
        _rule = definition.Trigger is { Enabled: true, ItemId: not null, Threshold: not null } rule
            ? new(rule.ItemId, rule.Comparison, rule.Threshold.Value) : null;
        RangeStartUtc = ordered.FirstOrDefault()?.SampledAtUtc ?? latest;
        RangeEndUtc = ordered.LastOrDefault()?.SampledAtUtc ?? RangeStartUtc;
        var samples = ordered.Select(batch => batch.Samples.ToDictionary(sample => sample.ItemId, StringComparer.Ordinal)).ToArray();
        _hoverBatches = ordered;
        _hoverSamples = samples;
        _hoverPoints = definition.Points.Where(p => _filter is null || p.ItemId == _filter).ToArray();
        if (_filter is not null && _rule?.ItemId != _filter) _rule = null;
        Series = _hoverPoints.Select(point => BuildSeries(point, ordered, samples)).ToArray();
        UpdatePlotLayout();
        Invalidate();
    }

    private void UpdatePlotLayout() => AutoScrollMinSize = Size.Empty;
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdatePlotLayout(); Invalidate();
    }

    private Rectangle PlotBounds(int index) => new(90, 16,
        Math.Max(20, ClientSize.Width - 122 - (ShowEndLabels ? LogicalToDeviceUnits(192) : 0)),
        Math.Max(80, ClientSize.Height - 64));

    private bool ShowEndLabels => ClientSize.Width >= LogicalToDeviceUnits(850) && Series.Count <= 6;

    // The latest sample is drawn at Right, which Rectangle.Contains excludes.
    private static bool InPlot(Rectangle bounds, Point at) =>
        at.X >= bounds.Left && at.X <= bounds.Right && at.Y >= bounds.Top && at.Y < bounds.Bottom;

    private void ShowSample(object? sender, MouseEventArgs e)
    {
        if (_pinned >= 0)
        {
            Cursor = _detailsLink.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
            return;
        }
        var at = new Point(e.X - AutoScrollPosition.X, e.Y - AutoScrollPosition.Y);
        var bounds = PlotBounds(0);
        if (!InPlot(bounds, at)) { ClearInspection(); return; }
        var valueRange = ValueRange();
        var duration = Math.Max(.001, (RangeEndUtc - RangeStartUtc).TotalSeconds);
        var nearestRound = -1;
        var nearestDistance = double.PositiveInfinity;
        for (var index = 0; index < _hoverBatches.Count; index++)
        {
            var x = bounds.Left + (_hoverBatches[index].SampledAtUtc - RangeStartUtc).TotalSeconds
                / duration * bounds.Width;
            foreach (var point in _hoverPoints)
            {
                var sample = _hoverSamples[index].GetValueOrDefault(point.ItemId);
                var y = sample is { IsUsable: true, NumericValue: { } value }
                    ? bounds.Bottom - valueRange.Normalize(value) * bounds.Height
                    : GapMarkerY(bounds);
                var dx = x - at.X;
                var dy = y - at.Y;
                var distance = dx * dx + dy * dy;
                if (distance >= nearestDistance) continue;
                nearestDistance = distance;
                nearestRound = index;
            }
        }
        var hitRadius = 12D * DeviceDpi / 96D;
        if (nearestRound < 0 || nearestDistance > hitRadius * hitRadius)
        { ClearInspection(); return; }
        if (_hover != nearestRound) { _hover = nearestRound; Invalidate(); }
        var detail = DescribeRound(nearestRound);
        if (_sampleTip.GetToolTip(this) != detail) _sampleTip.SetToolTip(this, detail);
    }

    private string DescribeRound(int nearestRound)
    {
        var round = _hoverBatches[nearestRound];
        var roundSamples = _hoverSamples[nearestRound];
        var separator = MonitoringUi.Text("：");
        var rows = new string[_hoverPoints.Count + TipHeaderRows];
        rows[0] = $"{MonitoringUi.Text("客户端采样时间")}{separator}{round.SampledAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff}";
        rows[1] = string.Join('\t', MonitoringUi.Text("点位名称"), MonitoringUi.Text("数值"),
            UiText.Get("App.Nodes.Timestamp"), MonitoringUi.Text("质量码"));
        for (var index = 0; index < _hoverPoints.Count; index++)
        {
            var point = _hoverPoints[index];
            roundSamples.TryGetValue(point.ItemId, out var sample);
            var value = sample is { IsUsable: true } ? sample.DisplayValue : SampleIssue(sample);
            var timestamp = sample?.OpcTimestamp?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff") ?? "—";
            var quality = sample is null ? "—" : $"0x{sample.Quality:X4}";
            rows[index + TipHeaderRows] = string.Join('\t', point.Name.ReplaceLineEndings(" ").Replace('\t', ' '),
                value, timestamp, quality);
        }
        return string.Join("\n", rows);
    }

    private const int TipHeaderRows = 2;
    private int SampleTipLineHeight => Math.Max(Font.Height + 8,
        (int)Math.Round(22 * DeviceDpi / 96f));

    private int SampleTipRows(int height) => Math.Max(1,
        (height - LogicalToDeviceUnits(12)) / SampleTipLineHeight - TipHeaderRows);

    private Size SampleTipSize(int width, int height) => new(Math.Min(width, LogicalToDeviceUnits(624)),
        (TipHeaderRows + Math.Min(Series.Count, SampleTipRows(height))) * SampleTipLineHeight + LogicalToDeviceUnits(12));

    private void DrawSampleTip(Graphics graphics, Rectangle bounds, string detail)
    {
        using var background = new SolidBrush(UiTheme.Surface);
        using var border = new Pen(UiTheme.BorderStrong);
        graphics.FillRectangle(background, bounds);
        graphics.DrawRectangle(border, bounds.Left, bounds.Top, bounds.Width - 1, bounds.Height - 1);
        var padding = LogicalToDeviceUnits(6);
        var markerSize = LogicalToDeviceUnits(10);
        var nameLeft = bounds.Left + LogicalToDeviceUnits(30);
        var qualityLeft = bounds.Right - Math.Min(LogicalToDeviceUnits(80), bounds.Width / 6);
        var timeLeft = qualityLeft - Math.Min(LogicalToDeviceUnits(196), bounds.Width / 2);
        var valueLeft = nameLeft + (timeLeft - nameLeft) / 2;
        ReadOnlySpan<int> columns = [nameLeft, valueLeft, timeLeft, qualityLeft, bounds.Right];
        var lines = detail.Split('\n');
        var offset = _pinned < 0 ? 0 : _tipOffset;
        var active = _pinned >= 0 ? _pinned : _hover;
        var top = bounds.Top + padding;
        TextRenderer.DrawText(graphics, lines[0], Font,
            new Rectangle(bounds.Left + markerSize, top, bounds.Width - 2 * markerSize, SampleTipLineHeight),
            UiTheme.Accent, LabelFlags);
        top += SampleTipLineHeight;
        using var header = new SolidBrush(UiTheme.SurfaceRaised);
        graphics.FillRectangle(header, bounds.Left + 1, top, bounds.Width - 2, SampleTipLineHeight);
        for (var row = 1; row < lines.Length && top + SampleTipLineHeight <= bounds.Bottom; row++)
        {
            var index = row - TipHeaderRows;
            if (index >= 0 && index < offset) continue;
            var color = index < 0 ? UiTheme.MutedText : UiTheme.Text;
            if (index >= 0 && index < Series.Count && active >= 0)
            {
                var series = Series[index];
                DrawMarker(graphics, series, bounds.Left + markerSize * 1.5f, top + SampleTipLineHeight / 2f, markerSize);
                if (!_hoverSamples[active].TryGetValue(series.ItemId, out var sample) || !sample.IsUsable) color = UiTheme.Red;
                else if (_rule is not null && MonitoringTriggerEngine.Matches(sample, _rule)) color = UiTheme.Amber;
            }
            var cells = lines[row].Split('\t');
            for (var col = 0; col < cells.Length && col < columns.Length - 1; col++)
                TextRenderer.DrawText(graphics, cells[col], Font,
                    new Rectangle(columns[col], top, columns[col + 1] - columns[col] - padding, SampleTipLineHeight),
                    color, LabelFlags | TextFormatFlags.NoPadding);
            top += SampleTipLineHeight;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.Clear(BackColor);
        if (!_hasData || Series.Count == 0)
        {
            TextRenderer.DrawText(e.Graphics, MonitoringUi.Text("暂无采样数据"), Font, ClientRectangle, UiTheme.MutedText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
        var valueRange = ValueRange();
        for (var index = 0; index < Series.Count; index++)
        {
            var series = Series[index];
            DrawSeries(e.Graphics, series, PlotBounds(0), valueRange, index == 0);
        }
        var bounds = PlotBounds(0);
        if (ShowEndLabels) DrawEndLabels(e.Graphics, bounds, valueRange);
        var active = _pinned >= 0 ? _pinned : _hover;
        if (active >= 0) DrawCursor(e.Graphics, bounds, valueRange, active);
    }

    private MonitoringNumericRange ValueRange()
    {
        var values = Series.SelectMany(series => series.Segments).SelectMany(segment => segment).Select(point => point.Value).ToArray();
        var min = values.Length == 0 ? 0 : values.Min();
        var max = values.Length == 0 ? 1 : values.Max();
        if (_rule is { } rule) { min = Math.Min(min, rule.Threshold); max = Math.Max(max, rule.Threshold); }
        return MonitoringNumericRange.Create(min, max, .05);
    }

    private static int GapMarkerY(Rectangle bounds) => bounds.Bottom - 9;

    private void DrawSeries(Graphics graphics, MonitoringTrendSeries series, Rectangle bounds,
        MonitoringNumericRange valueRange, bool drawAxes)
    {
        var threshold = _rule?.ItemId == series.ItemId ? _rule.Threshold : (double?)null;
        var duration = Math.Max(.001, (series.RangeEndUtc - series.RangeStartUtc).TotalSeconds);
        float X(DateTimeOffset time) => (float)(bounds.Left + Math.Clamp((time - series.RangeStartUtc).TotalSeconds / duration, 0, 1) * bounds.Width);
        float Y(double value) => (float)(bounds.Bottom - valueRange.Normalize(value) * bounds.Height);
        using var gridPen = new Pen(UiTheme.Border, .5F);
        var ticks = bounds.Width >= LogicalToDeviceUnits(800) ? 6 : 4;
        for (var tick = 0; drawAxes && tick <= ticks; tick++)
        {
            var fraction = tick / (double)ticks;
            var y = bounds.Bottom - (int)(bounds.Height * fraction);
            graphics.DrawLine(gridPen, bounds.Left, y, bounds.Right, y);
            TextRenderer.DrawText(graphics, valueRange.Interpolate(fraction).ToString("G5"), Font,
                new Rectangle(0, y - 10, 82, 20), ForeColor, TextFormatFlags.Right);
            var x = bounds.Left + (int)(bounds.Width * fraction);
            graphics.DrawLine(gridPen, x, bounds.Top, x, bounds.Bottom);
            var time = series.RangeStartUtc.AddTicks((long)((series.RangeEndUtc - series.RangeStartUtc).Ticks * fraction));
            var alignment = tick == 0 ? TextFormatFlags.Left : tick == ticks ? TextFormatFlags.Right : TextFormatFlags.HorizontalCenter;
            var label = new Rectangle(tick == 0 ? x : tick == ticks ? x - 110 : x - 55, bounds.Bottom + 4, 110, 22);
            TextRenderer.DrawText(graphics, time.ToLocalTime().ToString(duration < ticks ? "HH:mm:ss.fff" : "HH:mm:ss"), Font, label, ForeColor, alignment);
        }
        using var pen = new Pen(series.Color, 1.5F);
        var diameter = 6F * DeviceDpi / 96F;
        foreach (var segment in series.Segments)
        {
            for (var index = 1; index < segment.Count; index++)
                graphics.DrawLine(pen, X(segment[index - 1].TimeUtc), Y(segment[index - 1].Value),
                    X(segment[index].TimeUtc), Y(segment[index].Value));
            var stride = Math.Max(1, (int)Math.Ceiling(segment.Count * 16D / bounds.Width));
            for (var i = 0; i < segment.Count; i++)
                if (i % stride == 0 || i == segment.Count - 1)
                    DrawMarker(graphics, series, X(segment[i].TimeUtc), Y(segment[i].Value), diameter);
        }
        foreach (var gap in series.GapsUtc)
        {
            var x = X(gap);
            AppIcons.Draw(graphics, AppIcon.Error, new Rectangle((int)x - 8, GapMarkerY(bounds) - 8, 16, 16), UiTheme.Red, 14);
        }
        if (threshold is { } t)
        {
            using var thresholdPen = new Pen(Color.DarkOrange) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
            graphics.DrawLine(thresholdPen, bounds.Left, Y(t), bounds.Right, Y(t));
            var op = _rule!.Comparison switch
            {
                NumericComparison.LessThan => "<", NumericComparison.LessThanOrEqual => "≤",
                NumericComparison.GreaterThan => ">", NumericComparison.GreaterThanOrEqual => "≥", _ => "="
            };
            var label = $"{series.Name}  {op} {t:G8}";
            var width = Math.Min(bounds.Width / 2, TextRenderer.MeasureText(label, Font).Width + 12);
            var badge = new Rectangle(bounds.Left + 6, Math.Max(bounds.Top, (int)Y(t) - Font.Height - 8), width, Font.Height + 6);
            using var fill = new SolidBrush(UiTheme.AmberSurface);
            graphics.FillRectangle(fill, badge);
            TextRenderer.DrawText(graphics, label, Font, badge, UiTheme.Amber, LabelFlags);
        }
    }

    private MonitoringTrendSeries BuildSeries(MonitoringPoint point, IReadOnlyList<MonitoringBatch> batches,
        IReadOnlyList<Dictionary<string, MonitoringSample>> samples)
    {
        var segments = new List<IReadOnlyList<MonitoringTrendPoint>>();
        var current = new List<MonitoringTrendPoint>();
        var gaps = new List<DateTimeOffset>();
        DateTimeOffset? previous = null;
        for (var index = 0; index < batches.Count; index++)
        {
            var batch = batches[index];
            if (previous is { } time && batch.SampledAtUtc - time > TimeSpan.FromSeconds(_interval * 1.5))
            {
                if (current.Count > 0) { segments.Add(current.ToArray()); current.Clear(); }
                gaps.Add(time.AddSeconds(_interval));
            }
            previous = batch.SampledAtUtc;
            samples[index].TryGetValue(point.ItemId, out var sample);
            if (sample is { IsUsable: true, NumericValue: { } value }) current.Add(new(batch.SampledAtUtc, value));
            else
            {
                if (current.Count > 0) { segments.Add(current.ToArray()); current.Clear(); }
                gaps.Add(batch.SampledAtUtc);
            }
        }
        if (current.Count > 0) segments.Add(current.ToArray());
        var ordinal = PointIndex(point.ItemId);
        return new(point.Name, point.ItemId, ordinal < Palette.Length ? Palette[ordinal] : StableColor(point.ItemId), RangeStartUtc, RangeEndUtc,
            segments, gaps);
    }

    private const TextFormatFlags LabelFlags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
        | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;

    private int PointIndex(string id)
    {
        var points = _sourceDefinition!.Points;
        for (var i = 0; i < points.Count; i++) if (points[i].ItemId == id) return i;
        return 0;
    }

    private void DrawMarker(Graphics graphics, MonitoringTrendSeries series, float x, float y, float size)
    {
        using var brush = new SolidBrush(series.Color);
        var r = size / 2;
        switch (PointIndex(series.ItemId) % 3)
        {
            case 0: graphics.FillEllipse(brush, x - r, y - r, size, size); break;
            case 1: graphics.FillPolygon(brush, new PointF[] { new(x, y - r), new(x + r, y), new(x, y + r), new(x - r, y) }); break;
            default: graphics.FillRectangle(brush, x - r, y - r, size, size); break;
        }
    }

    internal void DrawLegend(Graphics graphics, Rectangle bounds, int right)
    {
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var left = 10;
        for (var index = 0; index < Series.Count; index++)
        {
            var series = Series[index];
            var width = Math.Min(LogicalToDeviceUnits(180), TextRenderer.MeasureText(series.Name, Font).Width + 8);
            if (left + width + 70 > right && index > 0)
            {
                TextRenderer.DrawText(graphics, $"+{Series.Count - index}", Font, new Rectangle(left, 0, 55, bounds.Height), UiTheme.MutedText, LabelFlags);
                break;
            }
            var y = bounds.Height / 2;
            using var line = new Pen(series.Color, 2);
            graphics.DrawLine(line, left, y, left + 26, y);
            DrawMarker(graphics, series, left + 13, y, 10);
            TextRenderer.DrawText(graphics, series.Name, Font, new Rectangle(left + 32, 0, width, bounds.Height), ForeColor, LabelFlags);
            left += width + 50;
        }
    }

    private void DrawEndLabels(Graphics graphics, Rectangle bounds, MonitoringNumericRange range)
    {
        var height = Font.Height + 6;
        if (Series.Count * height > bounds.Height) return;
        var nextY = bounds.Top;
        var left = Series.Count;
        var latest = _hoverSamples[^1];
        foreach (var series in Series.OrderByDescending(s => latest.GetValueOrDefault(s.ItemId)?.NumericValue))
        {
            var sample = latest.GetValueOrDefault(series.ItemId);
            var ok = sample is { IsUsable: true };
            var y = ok ? bounds.Bottom - (int)(range.Normalize(sample!.NumericValue!.Value) * bounds.Height) : bounds.Bottom;
            var top = Math.Clamp(y - height / 2, nextY, bounds.Bottom - left * height);
            var label = ok ? sample!.DisplayValue : SampleIssue(sample);
            var width = Math.Min(LogicalToDeviceUnits(88), TextRenderer.MeasureText(label, Font).Width + 6);
            var start = bounds.Right + 14;
            DrawMarker(graphics, series, start, top + height / 2, 9);
            TextRenderer.DrawText(graphics, series.Name, Font, new Rectangle(start + 9, top, ClientSize.Width - start - width - 16, height), ForeColor, LabelFlags);
            TextRenderer.DrawText(graphics, label, Font, new Rectangle(ClientSize.Width - width - 4, top, width, height),
                ok ? ForeColor : UiTheme.Red, LabelFlags | TextFormatFlags.Right);
            nextY = top + height;
            left--;
        }
    }

    private static string SampleIssue(MonitoringSample? sample) => MonitoringUi.Text(sample switch
    {
        null => "缺失采样",
        { Error.Length: > 0 } => "读取失败",
        _ when (sample.Quality & 0xC0) != 0xC0 => "质量无效",
        _ => "非数值"
    });

    private void DrawCursor(Graphics graphics, Rectangle bounds, MonitoringNumericRange range, int active)
    {
        var time = _hoverBatches[active].SampledAtUtc;
        var duration = Math.Max(.001, (RangeEndUtc - RangeStartUtc).TotalSeconds);
        var x = bounds.Left + (int)((time - RangeStartUtc).TotalSeconds / duration * bounds.Width);
        using var pen = new Pen(UiTheme.MutedText) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
        graphics.DrawLine(pen, x, bounds.Top, x, bounds.Bottom);
        foreach (var series in Series)
        {
            if (_hoverSamples[active].GetValueOrDefault(series.ItemId) is not { IsUsable: true } sample) continue;
            var y = bounds.Bottom - (int)(range.Normalize(sample.NumericValue!.Value) * bounds.Height);
            graphics.FillEllipse(Brushes.White, x - 7, y - 7, 14, 14);
            DrawMarker(graphics, series, x, y, 10);
        }
        if (_pinned < 0) return;
        var size = SampleTipSize(ClientSize.Width - 8, bounds.Height - 36);
        var width = size.Width;
        var height = size.Height;
        var left = Math.Clamp(x > bounds.Left + bounds.Width / 2 ? x - width - 26 : x + 26,
            4, ClientSize.Width - width - 4);
        var top = bounds.Top + Math.Max(0, (bounds.Height - height - 34) / 2);
        var rows = SampleTipRows(height);
        _tipOffset = Math.Min(_tipOffset, Math.Max(0, Series.Count - rows));
        DrawSampleTip(graphics, new Rectangle(left, top, width, height), DescribeRound(active));
        _detailsLink = new Rectangle(left, top + height, width, 32);
        using var background = new SolidBrush(UiTheme.SurfaceRaised);
        graphics.FillRectangle(background, _detailsLink);
        TextRenderer.DrawText(graphics, MonitoringUi.Text("查看本次明细"), Font, Rectangle.Inflate(_detailsLink, -10, 0),
            UiTheme.Accent, LabelFlags);
        if (rows < Series.Count)
            TextRenderer.DrawText(graphics, $"{_tipOffset + 1}–{Math.Min(_tipOffset + rows, Series.Count)} / {Series.Count}",
                Font, Rectangle.Inflate(_detailsLink, -34, 0), UiTheme.MutedText, LabelFlags | TextFormatFlags.Right);
        AppIcons.Draw(graphics, AppIcon.ChevronRight, new Rectangle(_detailsLink.Right - 32, _detailsLink.Y, 26, 32), UiTheme.Accent, 16);
    }

    private static Color StableColor(string itemId)
    {
        uint hash = 2166136261;
        foreach (var ch in itemId) hash = (hash ^ ch) * 16777619;
        var hue = hash % 360 / 60.0;
        var x = (int)(150 * (1 - Math.Abs(hue % 2 - 1)));
        var rgb = (int)hue switch { 0 => (150, x, 0), 1 => (x, 150, 0), 2 => (0, 150, x),
            3 => (0, x, 150), 4 => (x, 0, 150), _ => (150, 0, x) };
        return Color.FromArgb(rgb.Item1 + 35, rgb.Item2 + 35, rgb.Item3 + 35);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) _sampleTip.Dispose();
        base.Dispose(disposing);
    }
}
