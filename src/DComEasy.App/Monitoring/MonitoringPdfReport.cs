using System.Globalization;
using System.Text;
using DComEasy.App.Reports;
using DComEasy.Core.Monitoring;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace DComEasy.App.Monitoring;

public static class MonitoringPdfReport
{
    private const int PointsPerTable = 6;
    private const int TableRowHeight = 18;
    private static readonly object RenderLock = new();
    private static readonly XColor[] Palette =
    [
        XColor.FromArgb(37, 99, 235), XColor.FromArgb(22, 163, 74), XColor.FromArgb(147, 51, 234),
        XColor.FromArgb(234, 88, 12), XColor.FromArgb(8, 145, 178), XColor.FromArgb(190, 24, 93)
    ];

    public static byte[] Render(MonitoringEventSnapshot snapshot, CultureInfo culture)
    {
        lock (RenderLock)
        {
            GlobalFontSettings.FontResolver ??= new MonitoringFontResolver();
            var layout = MonitoringReportLayout.Create(snapshot, culture, DateTimeOffset.UtcNow);
            using var document = new PdfDocument();
            document.Info.Title = layout.Title;
            document.Info.Creator = "DComEasy";
            var regular = new XFont("DComEasy Report Sans", 8, XFontStyleEx.Regular,
                new XPdfFontOptions(PdfFontEncoding.Unicode));
            var heading = new XFont("DComEasy Report Sans", 13, XFontStyleEx.Regular,
                new XPdfFontOptions(PdfFontEncoding.Unicode));
            using (var overview = new OverviewWriter(document, layout, snapshot, culture, regular, heading))
                overview.Draw();

            if (layout.PointPlots.Count > 0)
            {
                var page = NewPage(document);
                var chinese = culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
                var summary = SelectSummaryBatches(snapshot);
                var tableHeight = 42 + summary.Length * TableRowHeight;
                var tableOnChartPage = snapshot.Points.Count <= PointsPerTable;
                using (var graphics = XGraphics.FromPdfPage(page))
                {
                    DrawPageHeader(graphics, page, chinese ? "多点趋势" : "Multi-point trend",
                        snapshot.TaskName, heading, regular);
                    var tableTop = 552 - tableHeight;
                    var chartBottom = tableOnChartPage ? tableTop - 6 : 552;
                    var bounds = new XRect(75, 92, page.Width.Point - 120, chartBottom - 92);
                    var values = layout.PointPlots.SelectMany(plot => plot.Segments).SelectMany(segment => segment)
                        .Select(point => point.Value).Concat(layout.PointPlots.Where(plot => plot.Threshold.HasValue)
                            .Select(plot => plot.Threshold!.Value)).ToArray();
                    var minimum = values.Length == 0 ? 0 : values.Min();
                    var maximum = values.Length == 0 ? 1 : values.Max();
                    var valueRange = MonitoringNumericRange.Create(minimum, maximum, .08);
                    for (var index = 0; index < layout.PointPlots.Count; index++)
                        DrawPlot(graphics, layout.PointPlots[index], index, bounds, regular,
                            valueRange, index == 0);
                    DrawSparseValueLabels(graphics, layout.PointPlots, bounds, regular, valueRange);
                    if (tableOnChartPage)
                        DrawValueTable(graphics, snapshot, summary, 32, tableTop, 0, snapshot.Points.Count,
                            chinese, regular);
                }
                if (!tableOnChartPage) DrawValueTablePages(document, snapshot, summary, chinese, regular, heading);
            }

            for (var index = 0; index < document.PageCount; index++)
            {
                using var graphics = XGraphics.FromPdfPage(document.Pages[index], XGraphicsPdfPageOptions.Append);
                graphics.DrawString($"DComEasy  ·  {index + 1} / {document.PageCount}", regular, XBrushes.Gray,
                    new XRect(32, document.Pages[index].Height.Point - 24,
                        document.Pages[index].Width.Point - 64, 12), XStringFormats.TopRight);
            }
            using var stream = new MemoryStream();
            document.Save(stream, false);
            return stream.ToArray();
        }
    }

    private static PdfPage NewPage(PdfDocument document)
    {
        var page = document.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        page.Orientation = PdfSharp.PageOrientation.Landscape;
        return page;
    }

    private static void DrawPageHeader(XGraphics graphics, PdfPage page, string title, string subtitle,
        XFont heading, XFont regular)
    {
        var dark = new XSolidBrush(XColor.FromArgb(26, 54, 93));
        var muted = new XSolidBrush(XColor.FromArgb(94, 111, 133));
        graphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(37, 99, 235)), 32, 30, 4, 39);
        graphics.DrawString(title, heading, dark, new XPoint(45, 47));
        graphics.DrawString(Fit(subtitle, regular, page.Width.Point - 90, graphics), regular, muted,
            new XRect(45, 53, page.Width.Point - 90, 15), XStringFormats.TopLeft);
        graphics.DrawLine(new XPen(XColor.FromArgb(215, 225, 238), .7), 32, 75, page.Width.Point - 32, 75);
    }

    private static string Fit(string value, XFont font, double width, XGraphics graphics)
    {
        if (graphics.MeasureString(value, font).Width <= width) return value;
        var text = value;
        while (text.Length > 0 && graphics.MeasureString(text + "…", font).Width > width)
            text = text[..^1];
        return text + "…";
    }

    private sealed class OverviewWriter : IDisposable
    {
        private const double Left = 32, Right = 810, Bottom = 551;
        private readonly PdfDocument _document;
        private readonly MonitoringReportLayout _layout;
        private readonly MonitoringEventSnapshot _snapshot;
        private readonly CultureInfo _culture;
        private readonly XFont _regular, _heading;
        private readonly XFont _label = new("DComEasy Report Sans", 7.5, XFontStyleEx.Regular,
            new XPdfFontOptions(PdfFontEncoding.Unicode));
        private readonly XPen _border = new(XColor.FromArgb(213, 223, 236), .55);
        private readonly XBrush _ink = new XSolidBrush(XColor.FromArgb(34, 48, 68));
        private readonly XBrush _muted = new XSolidBrush(XColor.FromArgb(87, 104, 127));
        private readonly XBrush _tint = new XSolidBrush(XColor.FromArgb(246, 249, 253));
        private XGraphics? _graphics;
        private double _y;
        private bool Chinese => _culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
        private string T(string chinese, string english) => Chinese ? chinese : english;
        private string Time(DateTimeOffset value) => value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff zzz", _culture);

        internal OverviewWriter(PdfDocument document, MonitoringReportLayout layout, MonitoringEventSnapshot snapshot,
            CultureInfo culture, XFont regular, XFont heading)
        {
            _document = document; _layout = layout; _snapshot = snapshot; _culture = culture;
            _regular = regular; _heading = heading;
        }

        internal void Draw()
        {
            NewOverviewPage(false);
            Summary();
            Section(T("01  任务信息", "01  Task details"));
            FieldRow((T("任务名称", "Task"), _snapshot.TaskName),
                (T("采样间隔", "Interval"), $"{_snapshot.SamplingIntervalSeconds} s"));
            FieldRow((T("服务器", "Server"), $"{_snapshot.Server.Host}:{_snapshot.Server.Port}"),
                MonitoringReportLayout.ServerIdentifier(_snapshot.Server));

            Section(T("02  检测时间", "02  Event timeline"));
            FieldRow((T("任务启动", "Started"), Time(_snapshot.DetectionStartedAtUtc)),
                (T("触发时间", "Triggered"), Time(_snapshot.Trigger.TriggeredAtUtc)));
            FieldRow((T("实际起点", "Actual start"), Time(_snapshot.ActualStartUtc)),
                (T("实际终点", "Actual end"), Time(_snapshot.ActualEndUtc)));
            var before = (_snapshot.Trigger.TriggeredAtUtc - _snapshot.Trigger.RequestedWindowStartUtc).TotalSeconds;
            var after = (_snapshot.Trigger.WindowEndUtc - _snapshot.Trigger.TriggeredAtUtc).TotalSeconds;
            FieldRow((T("配置窗口", "Window"), T($"前 {before:0} 秒 / 后 {after:0} 秒", $"{before:0} s before / {after:0} s after")),
                (T("报告生成", "Generated"), Time(_layout.GeneratedAtUtc)));

            Section(T("03  触发详情", "03  Trigger details"));
            var rule = _snapshot.Trigger.Rule;
            var point = _snapshot.Points.FirstOrDefault(item => item.ItemId == rule.ItemId);
            var comparison = rule.Comparison switch
            {
                DComEasy.Core.Monitoring.NumericComparison.LessThan => "<",
                DComEasy.Core.Monitoring.NumericComparison.LessThanOrEqual => "≤",
                DComEasy.Core.Monitoring.NumericComparison.GreaterThan => ">",
                DComEasy.Core.Monitoring.NumericComparison.GreaterThanOrEqual => "≥",
                DComEasy.Core.Monitoring.NumericComparison.Equal => "=",
                _ => "?"
            };
            FieldRow((T("触发点", "Trigger point"), point?.Name ?? rule.ItemId),
                (T("规则", "Rule"), $"{rule.ItemId} {comparison} {rule.Threshold.ToString("R", CultureInfo.InvariantCulture)}"));
            FieldRow((T("触发值", "Value"), _snapshot.Trigger.TriggerSample.DisplayValue),
                (T("质量", "Quality"), $"0x{_snapshot.Trigger.TriggerSample.Quality:X4}"));
            FieldRow((T("OPC 时间戳", "OPC timestamp"), _snapshot.Trigger.TriggerSample.OpcTimestamp is { } opc ? Time(opc) : "—"),
                ("ItemID", rule.ItemId));

            Section(T("04  数据完整性", "04  Data integrity"));
            foreach (var note in _layout.IntegrityNotes) Note(note);

            Section(T("05  监测点位", "05  Monitored points"));
            PointHeader();
            for (var index = 0; index < _snapshot.Points.Count; index++)
            {
                var monitoredPoint = _snapshot.Points[index];
                var height = Math.Max(21, Math.Max(Wrap(monitoredPoint.Name, 245).Count,
                    Wrap(monitoredPoint.ItemId, Right - Left - 350).Count) * 11 + 10);
                if (_y + height > Bottom)
                {
                    NewOverviewPage(true);
                    Section(T("05  监测点位（续）", "05  Monitored points (continued)"));
                    PointHeader();
                }
                PointRow(index + 1, monitoredPoint.Name, monitoredPoint.ItemId);
            }
        }

        private void NewOverviewPage(bool continuation)
        {
            _graphics?.Dispose();
            var page = NewPage(_document);
            _graphics = XGraphics.FromPdfPage(page);
            DrawPageHeader(_graphics, page, T("监测事件报告", "Monitoring event report"),
                continuation ? T($"{_snapshot.TaskName} · 点位清单续页", $"{_snapshot.TaskName} · point list continued")
                    : _snapshot.TaskName, _heading, _regular);
            _y = 82;
        }

        private void Ensure(double height)
        {
            if (_y + height > Bottom) NewOverviewPage(true);
        }

        private void Summary()
        {
            Ensure(37);
            _graphics!.DrawRectangle(new XSolidBrush(XColor.FromArgb(236, 243, 253)), Left, _y, Right - Left, 35);
            _graphics.DrawRectangle(new XSolidBrush(XColor.FromArgb(37, 99, 235)), Left, _y, 3, 35);
            _graphics.DrawString(T("触发时刻", "Trigger time"), _label, _muted, new XPoint(Left + 12, _y + 12));
            _graphics.DrawString(Time(_snapshot.Trigger.TriggeredAtUtc), _regular, _ink,
                new XPoint(Left + 12, _y + 26));
            _graphics.DrawString(T("监测点位", "Points"), _label, _muted, new XPoint(Left + 384, _y + 12));
            _graphics.DrawString(_snapshot.Points.Count.ToString(_culture), _regular, _ink,
                new XPoint(Left + 384, _y + 26));
            _y += 42;
        }

        private void Section(string title)
        {
            Ensure(25);
            _graphics!.DrawString(title, _regular, new XSolidBrush(XColor.FromArgb(25, 65, 120)),
                new XPoint(Left, _y + 10));
            _graphics.DrawLine(_border, Left, _y + 16, Right, _y + 16);
            _y += 22;
        }

        private void FieldRow((string Label, string Value) left, (string Label, string Value) right)
        {
            var width = (Right - Left) / 2;
            var leftLines = Wrap(left.Value, width - 122);
            var rightLines = Wrap(right.Value, width - 122);
            var height = Math.Max(leftLines.Count, rightLines.Count) * 11 + 8;
            Ensure(height);
            FieldCell(Left, width, height, left.Label, leftLines);
            FieldCell(Left + width, width, height, right.Label, rightLines);
            _y += height;
        }

        private void FieldCell(double x, double width, double height, string label, IReadOnlyList<string> lines)
        {
            _graphics!.DrawRectangle(_border, XBrushes.White, x, _y, width, height);
            _graphics.DrawRectangle(_tint, x + .5, _y + .5, 106, height - 1);
            _graphics.DrawString(label, _label, _muted, new XPoint(x + 9, _y + 13));
            for (var index = 0; index < lines.Count; index++)
                _graphics.DrawString(lines[index], _regular, _ink, new XPoint(x + 116, _y + 13 + index * 11));
        }

        private void Note(string note)
        {
            var lines = Wrap(note, Right - Left - 30);
            var height = Math.Max(18, lines.Count * 11 + 7);
            Ensure(height);
            _graphics!.DrawRectangle(_border, XBrushes.White, Left, _y, Right - Left, height);
            _graphics.DrawEllipse(new XSolidBrush(XColor.FromArgb(234, 135, 28)), Left + 10, _y + 8, 4, 4);
            for (var index = 0; index < lines.Count; index++)
                _graphics.DrawString(lines[index], _label, _ink, new XPoint(Left + 22, _y + 13 + index * 11));
            _y += height;
        }

        private void PointHeader()
        {
            Ensure(20);
            _graphics!.DrawRectangle(new XSolidBrush(XColor.FromArgb(233, 240, 249)), Left, _y, Right - Left, 19);
            _graphics.DrawString(T("序号", "No."), _label, _muted, new XPoint(Left + 9, _y + 13));
            _graphics.DrawString(T("曲线颜色 / 点位名称", "Line color / point"), _label, _muted,
                new XPoint(Left + 55, _y + 13));
            _graphics.DrawString("ItemID", _label, _muted, new XPoint(Left + 338, _y + 13));
            _y += 19;
        }

        private void PointRow(int number, string name, string itemId)
        {
            var nameLines = Wrap(name, 245);
            var idLines = Wrap(itemId, Right - Left - 350);
            var height = Math.Max(21, Math.Max(nameLines.Count, idLines.Count) * 11 + 10);
            Ensure(height);
            _graphics!.DrawRectangle(_border, number % 2 == 0 ? _tint : XBrushes.White,
                Left, _y, Right - Left, height);
            _graphics.DrawString(number.ToString(_culture), _label, _muted, new XPoint(Left + 9, _y + 14));
            var seriesColor = Palette[(number - 1) % Palette.Length];
            _graphics.DrawLine(new XPen(seriesColor, 2.2), Left + 51, _y + 11, Left + 65, _y + 11);
            _graphics.DrawEllipse(new XSolidBrush(seriesColor), Left + 56, _y + 8.5, 5, 5);
            for (var index = 0; index < nameLines.Count; index++)
                _graphics.DrawString(nameLines[index], _regular, _ink, new XPoint(Left + 73, _y + 14 + index * 11));
            for (var index = 0; index < idLines.Count; index++)
                _graphics.DrawString(idLines[index], _label, _ink, new XPoint(Left + 338, _y + 14 + index * 11));
            _y += height;
        }

        private List<string> Wrap(string value, double width)
        {
            var result = new List<string>();
            foreach (var paragraph in value.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                var line = new StringBuilder();
                foreach (var rune in paragraph.EnumerateRunes())
                {
                    var next = rune.ToString();
                    if (line.Length > 0 && _graphics!.MeasureString(line.ToString() + next, _regular).Width > width)
                    {
                        result.Add(line.ToString());
                        line.Clear();
                    }
                    line.Append(next);
                }
                result.Add(line.ToString());
            }
            return result;
        }

        public void Dispose() => _graphics?.Dispose();
    }

    private static MonitoringBatch[] SelectSummaryBatches(MonitoringEventSnapshot snapshot)
    {
        var ordered = snapshot.Batches.OrderBy(batch => batch.SampledAtUtc)
            .ThenBy(batch => batch.RoundId).ToArray();
        if (ordered.Length == 0) return [];
        var triggerIndex = Array.FindIndex(ordered,
            batch => batch.RoundId == snapshot.Trigger.TriggerSample.RoundId);
        if (triggerIndex < 0)
            triggerIndex = Enumerable.Range(0, ordered.Length).MinBy(index =>
                Math.Abs((ordered[index].SampledAtUtc - snapshot.Trigger.TriggeredAtUtc).Ticks));
        var first = Math.Max(0, triggerIndex - 3);
        var last = Math.Min(ordered.Length - 1, triggerIndex + 3);
        return ordered[first..(last + 1)];
    }

    private static void DrawValueTablePages(PdfDocument document, MonitoringEventSnapshot snapshot,
        IReadOnlyList<MonitoringBatch> summary, bool chinese, XFont regular, XFont heading)
    {
        var tableSpacing = 62 + summary.Count * TableRowHeight;
        var tablesPerPage = 460 / tableSpacing;
        for (var start = 0; start < snapshot.Points.Count; start += tablesPerPage * PointsPerTable)
        {
            var page = NewPage(document);
            using var graphics = XGraphics.FromPdfPage(page);
            DrawPageHeader(graphics, page, chinese ? "采样值摘要" : "Sample values",
                snapshot.TaskName, heading, regular);
            for (var group = 0; group < tablesPerPage; group++)
            {
                var first = start + group * PointsPerTable;
                if (first >= snapshot.Points.Count) break;
                DrawValueTable(graphics, snapshot, summary, 32, 92 + group * tableSpacing, first,
                    Math.Min(PointsPerTable, snapshot.Points.Count - first), chinese, regular);
            }
        }
    }

    private static void DrawValueTable(XGraphics graphics, MonitoringEventSnapshot snapshot,
        IReadOnlyList<MonitoringBatch> summary, double left, double top, int firstPoint, int pointCount,
        bool chinese, XFont font)
    {
        const double width = 778, timeWidth = 140;
        var grid = new XPen(XColor.FromArgb(213, 223, 236), .5);
        var ink = new XSolidBrush(XColor.FromArgb(34, 48, 68));
        var muted = new XSolidBrush(XColor.FromArgb(87, 104, 127));
        var label = chinese ? "采样值摘要" : "Sample values";
        if (pointCount < snapshot.Points.Count)
            label = (chinese ? "点位 " : "Tags ") + $"{firstPoint + 1}–{firstPoint + pointCount}";
        graphics.DrawString(label, font, ink, new XPoint(left, top + 10));
        graphics.DrawString(chinese ? "橙色行为触发时刻，完整记录见 CSV" : "The orange row marks the trigger. See CSV for all samples.",
            font, muted, new XRect(left + 102, top, width - 102, 13), XStringFormats.TopLeft);
        var headerY = top + 18;
        graphics.DrawRectangle(grid, new XSolidBrush(XColor.FromArgb(233, 240, 249)),
            left, headerY, width, 20);
        graphics.DrawString(chinese ? "时间" : "Time", font, ink,
            new XRect(left + 8, headerY + 4, timeWidth - 12, 13), XStringFormats.TopLeft);
        var pointWidth = (width - timeWidth) / pointCount;
        for (var column = 0; column < pointCount; column++)
        {
            var index = firstPoint + column;
            var point = snapshot.Points[index];
            var x = left + timeWidth + column * pointWidth;
            var color = Palette[index % Palette.Length];
            graphics.DrawLine(grid, x, headerY, x, headerY + 20);
            graphics.DrawLine(new XPen(color, 2), x + 6, headerY + 10, x + 18, headerY + 10);
            graphics.DrawEllipse(new XSolidBrush(color), x + 10, headerY + 8, 4, 4);
            graphics.DrawString(Fit($"{index + 1}. {point.Name}", font, pointWidth - 26, graphics), font,
                ink, new XRect(x + 22, headerY + 4, pointWidth - 26, 13), XStringFormats.TopLeft);
        }
        for (var row = 0; row < summary.Count; row++)
        {
            var batch = summary[row];
            var y = headerY + 20 + row * TableRowHeight;
            var background = batch.RoundId == snapshot.Trigger.TriggerSample.RoundId
                ? new XSolidBrush(XColor.FromArgb(255, 238, 213))
                : row % 2 == 0 ? XBrushes.White : new XSolidBrush(XColor.FromArgb(247, 249, 252));
            graphics.DrawRectangle(grid, background, left, y, width, TableRowHeight);
            var time = batch.SampledAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            graphics.DrawString(time, font, ink, new XRect(left + 8, y + 3, timeWidth - 12, 13), XStringFormats.TopLeft);
            for (var column = 0; column < pointCount; column++)
            {
                var point = snapshot.Points[firstPoint + column];
                var sample = batch.Samples.FirstOrDefault(item =>
                    string.Equals(item.ItemId, point.ItemId, StringComparison.Ordinal));
                var value = sample switch
                {
                    null => "—",
                    { Error: { Length: > 0 } } => chinese ? "读取失败" : "Read error",
                    { Quality: var quality } when (quality & 0xC0) != 0xC0 =>
                        chinese ? "质量异常" : "Bad quality",
                    _ => sample.DisplayValue
                };
                var x = left + timeWidth + column * pointWidth;
                graphics.DrawString(Fit(value, font, pointWidth - 8, graphics), font,
                    sample is { IsUsable: false } ? muted : ink,
                    new XRect(x + 4, y + 3, pointWidth - 8, 13), XStringFormats.TopCenter);
                graphics.DrawLine(grid, x, y, x, y + TableRowHeight);
            }
        }
    }

    private static void DrawSparseValueLabels(XGraphics graphics,
        IReadOnlyList<MonitoringPointPlot> plots, XRect bounds, XFont font, MonitoringNumericRange valueRange)
    {
        var times = plots.SelectMany(plot => plot.Segments).SelectMany(segment => segment)
            .Select(point => point.TimeUtc).Distinct().Take(6).Count();
        if (times > 5 || plots.Count > 8) return;
        var chart = new XRect(bounds.X, bounds.Y, bounds.Width, bounds.Height - 28);
        var range = plots[0].RangeEndUtc - plots[0].RangeStartUtc;
        var seconds = Math.Max(.001, range.TotalSeconds);
        var occupied = new List<XRect>();
        for (var plotIndex = 0; plotIndex < plots.Count; plotIndex++)
        {
            var plot = plots[plotIndex];
            foreach (var point in plot.Segments.SelectMany(segment => segment))
            {
                var value = point.Value.ToString("G6", CultureInfo.InvariantCulture);
                var width = graphics.MeasureString(value, font).Width + 8;
                var x = chart.Left + Math.Clamp((point.TimeUtc - plot.RangeStartUtc).TotalSeconds / seconds, 0, 1) * chart.Width;
                var y = chart.Bottom - valueRange.Normalize(point.Value) * chart.Height;
                var candidates = new[]
                {
                    new XRect(x + 6, y - 18, width, 14), new XRect(x + 6, y + 5, width, 14),
                    new XRect(x - width - 6, y - 18, width, 14), new XRect(x - width - 6, y + 5, width, 14)
                };
                foreach (var label in candidates)
                {
                    if (label.Left < chart.Left + 2 || label.Right > chart.Right - 2
                        || label.Top < chart.Top + 2 || label.Bottom > chart.Bottom - 2
                        || occupied.Any(other => label.Left < other.Right + 3 && label.Right + 3 > other.Left
                            && label.Top < other.Bottom + 3 && label.Bottom + 3 > other.Top)) continue;
                    graphics.DrawRectangle(new XPen(Palette[plotIndex % Palette.Length], .5),
                        XBrushes.White, label);
                    graphics.DrawString(value, font, new XSolidBrush(Palette[plotIndex % Palette.Length]),
                        new XRect(label.X + 4, label.Y + 1, label.Width - 8, 12), XStringFormats.TopCenter);
                    occupied.Add(label);
                    break;
                }
            }
        }
    }

    private static void DrawPlot(XGraphics graphics, MonitoringPointPlot plot, int paletteIndex, XRect bounds,
        XFont font, MonitoringNumericRange valueRange, bool drawAxes)
    {
        var chart = new XRect(bounds.X, bounds.Y, bounds.Width, bounds.Height - 28);
        if (drawAxes) graphics.DrawRectangle(new XPen(XColors.LightGray, .6), XBrushes.White, chart);
        var seconds = Math.Max(0.001, (plot.RangeEndUtc - plot.RangeStartUtc).TotalSeconds);
        double X(DateTimeOffset time) => chart.Left + Math.Clamp((time - plot.RangeStartUtc).TotalSeconds / seconds, 0, 1) * chart.Width;
        double Y(double value) => chart.Bottom - valueRange.Normalize(value) * chart.Height;
        for (var tick = 0; drawAxes && tick <= 4; tick++)
        {
            var fraction = tick / 4D;
            var x = chart.Left + chart.Width * fraction;
            var y = chart.Bottom - chart.Height * fraction;
            graphics.DrawLine(new XPen(XColors.LightGray, .4), chart.Left, y, chart.Right, y);
            graphics.DrawLine(new XPen(XColors.LightGray, .4), x, chart.Top, x, chart.Bottom);
            graphics.DrawString(valueRange.Interpolate(fraction).ToString("G6", CultureInfo.InvariantCulture), font,
                XBrushes.Gray, new XRect(chart.Left - 62, y - 5, 56, 12), XStringFormats.TopRight);
            var time = plot.RangeStartUtc.AddTicks((long)((plot.RangeEndUtc - plot.RangeStartUtc).Ticks * fraction));
            graphics.DrawString(time.ToLocalTime().ToString("HH:mm:ss.fff"), font, XBrushes.Gray,
                new XRect(tick == 0 ? x : tick == 4 ? x - 80 : x - 40, chart.Bottom + 4, 80, 12),
                tick == 0 ? XStringFormats.TopLeft : tick == 4 ? XStringFormats.TopRight : XStringFormats.TopCenter);
        }

        var triggerX = X(plot.TriggerAtUtc);
        if (drawAxes) graphics.DrawLine(new XPen(XColors.Red, .8), triggerX, chart.Top, triggerX, chart.Bottom);
        if (plot.Threshold is { } thresholdValue)
            graphics.DrawLine(new XPen(XColors.DarkOrange, .8), chart.Left, Y(thresholdValue), chart.Right, Y(thresholdValue));
        var pen = new XPen(Palette[paletteIndex % Palette.Length], 1.1);
        var sampleBrush = new XSolidBrush(Palette[paletteIndex % Palette.Length]);
        foreach (var segment in plot.Segments)
        {
            for (var index = 1; index < segment.Count; index++)
                graphics.DrawLine(pen, X(segment[index - 1].TimeUtc), Y(segment[index - 1].Value),
                    X(segment[index].TimeUtc), Y(segment[index].Value));
            foreach (var point in segment)
                graphics.DrawEllipse(sampleBrush, X(point.TimeUtc) - 2.5, Y(point.Value) - 2.5, 5, 5);
        }
        foreach (var gap in plot.GapTimesUtc)
        {
            var x = X(gap);
            graphics.DrawLine(XPens.Red, x - 2, chart.Top + 2, x + 2, chart.Top + 6);
            graphics.DrawLine(XPens.Red, x + 2, chart.Top + 2, x - 2, chart.Top + 6);
        }
    }

    private sealed class MonitoringFontResolver : IFontResolver
    {
        private readonly Lazy<byte[]> _font = new(() =>
        {
            using var input = typeof(PdfDiagnosticReport).Assembly
                .GetManifestResourceStream("DComEasy.App.ReportSans.ttf")!;
            using var output = new MemoryStream();
            input.CopyTo(output);
            return output.ToArray();
        });

        public byte[] GetFont(string faceName) => _font.Value;
        public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) => new("ReportSans");
    }
}
