using System.Text;
using DComEasy.Core.Reports;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace DComEasy.App.Reports;

public static class PdfDiagnosticReport
{
    private static readonly object RenderLock = new();

    public static byte[] Render(DiagnosticReport report)
    {
        // PDFsharp's font resolver is process-wide; serialize setup and rendering.
        lock (RenderLock)
        {
            GlobalFontSettings.FontResolver ??= new ReportFontResolver();
            using var layout = new ReportLayout(report);
            return layout.Render();
        }
    }

    private sealed class ReportFontResolver : IFontResolver
    {
        private readonly Lazy<byte[]> _font = new(() =>
        {
            using var input = typeof(PdfDiagnosticReport).Assembly.GetManifestResourceStream("DComEasy.App.ReportSans.ttf")!;
            using var output = new MemoryStream();
            input.CopyTo(output);
            return output.ToArray();
        });
        public byte[] GetFont(string faceName) => _font.Value;
        public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) => new("ReportSans");
    }

    private sealed class ReportLayout : IDisposable
    {
        private const double Margin = 36, Bottom = 553, Line = 13, Pad = 6;
        private readonly DiagnosticReport _report;
        private readonly PdfDocument _document = new();
        private readonly XFont _font = new("DComEasy Report Sans", 9, XFontStyleEx.Regular, new XPdfFontOptions(PdfFontEncoding.Unicode));
        private readonly XFont _heading = new("DComEasy Report Sans", 12, XFontStyleEx.Regular, new XPdfFontOptions(PdfFontEncoding.Unicode));
        private readonly XBrush _accent = Brush(UiTheme.Accent);
        private readonly XBrush _text = Brush(UiTheme.Text);
        private readonly XBrush _mutedText = Brush(UiTheme.MutedText);
        private readonly XBrush _mutedSurface = Brush(UiTheme.Disabled);
        private readonly XBrush _good = Brush(UiTheme.Success);
        private readonly XBrush _warning = Brush(UiTheme.Amber);
        private readonly XBrush _bad = Brush(UiTheme.Red);
        private readonly XPen _border = new(XColor.FromArgb(UiTheme.Border.ToArgb()), .5);
        private XGraphics? _graphics;
        private double _y, _width;

        internal ReportLayout(DiagnosticReport report) => _report = report;

        private static XBrush Brush(Color color) => new XSolidBrush(XColor.FromArgb(color.ToArgb()));

        internal byte[] Render()
        {
            _document.Info.Title = _report.Title;
            _document.Info.Creator = "DComEasy";
            NewPage();
            foreach (var table in _report.Sections)
            {
                if (_y + 90 > Bottom) NewPage();
                TableHeader(table);
                var widths = table.Widths.Select(value => _width * value / 100).ToArray();
                foreach (var row in table.Rows)
                {
                    var lines = row.Select((cell, column) => Wrap(cell.Text, widths[column] - 2 * Pad)).ToArray();
                    var count = lines.Max(cell => cell.Count);
                    var offset = 0;
                    while (offset < count)
                    {
                        var available = (int)Math.Floor((Bottom - _y - 2 * Pad) / Line);
                        if (available < 1)
                        {
                            NewPage();
                            TableHeader(table);
                            available = (int)Math.Floor((Bottom - _y - 2 * Pad) / Line);
                        }
                        // Keep ordinary rows together; genuinely oversized rows continue on the next page.
                        if (offset == 0 && count > available && count * Line + 2 * Pad < 340)
                        {
                            NewPage();
                            TableHeader(table);
                            available = (int)Math.Floor((Bottom - _y - 2 * Pad) / Line);
                        }
                        var take = Math.Min(available, count - offset);
                        DrawCells(row, widths, lines, offset, take, false);
                        offset += take;
                    }
                }
                _y += 20;
            }
            _graphics!.Dispose();
            _graphics = null;
            for (var index = 0; index < _document.PageCount; index++)
            {
                var page = _document.Pages[index];
                using var graphics = XGraphics.FromPdfPage(page);
                graphics.DrawString($"DComEasy  ·  {_report.PageLabel} {index + 1} / {_document.PageCount}", _font,
                    _mutedText, new XRect(Margin, 568, _width, 15), XStringFormats.TopRight);
            }
            using var stream = new MemoryStream();
            _document.Save(stream, false);
            return stream.ToArray();
        }

        private void NewPage()
        {
            _graphics?.Dispose();
            var page = _document.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            page.Orientation = PdfSharp.PageOrientation.Landscape;
            _width = page.Width.Point - 2 * Margin;
            _graphics = XGraphics.FromPdfPage(page);
            _y = Margin;
            _graphics.DrawString(_report.Title, _heading, _accent, new XPoint(Margin, _y));
            _y += 17;
            foreach (var metadata in _report.Metadata)
                foreach (var text in Wrap(metadata, _width))
                {
                    _graphics.DrawString(text, _font, _mutedText, new XPoint(Margin, _y));
                    _y += Line;
                }
            if (_document.PageCount == 1)
                foreach (var text in Wrap(_report.Note, _width))
                {
                    _graphics.DrawString(text, _font, _mutedText, new XPoint(Margin, _y));
                    _y += Line;
                }
            _y += 12;
        }

        private void TableHeader(ReportTable table)
        {
            _graphics!.DrawString(table.Title, _heading, _accent, new XPoint(Margin, _y));
            _y += 13;
            var widths = table.Widths.Select(value => _width * value / 100).ToArray();
            var lines = table.Headers.Select((cell, column) => Wrap(cell, widths[column] - 2 * Pad)).ToArray();
            DrawCells(table.Headers.Select(text => new ReportCell(text)).ToArray(), widths, lines, 0, lines.Max(cell => cell.Count), true);
        }

        private void DrawCells(ReportCell[] cells, double[] widths, List<string>[] lines, int offset, int count, bool header)
        {
            var height = count * Line + 2 * Pad;
            var x = Margin;
            for (var column = 0; column < cells.Length; column++)
            {
                var background = header ? _accent : cells[column].Tone == ReportTone.Muted
                    ? _mutedSurface : XBrushes.White;
                _graphics!.DrawRectangle(_border, background, x, _y, widths[column], height);
                var ink = header ? XBrushes.White : cells[column].Tone switch
                {
                    ReportTone.Good => _good,
                    ReportTone.Warning => _warning,
                    ReportTone.Bad => _bad,
                    ReportTone.Muted => _mutedText, _ => _text
                };
                // Repeat shorter identity/status cells beside a long cell's continuation.
                var start = offset >= lines[column].Count ? 0 : offset;
                for (var line = start; line < Math.Min(start + count, lines[column].Count); line++)
                    _graphics.DrawString(lines[column][line], _font, ink, new XPoint(x + Pad, _y + Pad + 10 + (line - start) * Line));
                x += widths[column];
            }
            _y += height;
        }

        private List<string> Wrap(string text, double width)
        {
            var result = new List<string>();
            foreach (var paragraph in text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "    ").Split('\n'))
            {
                // Keep Chinese closing punctuation attached to the preceding character.
                // Measure the whole unit before wrapping rather than letting punctuation start a line.
                var units = new List<string>();
                foreach (var rune in paragraph.EnumerateRunes())
                {
                    var next = rune.ToString();
                    if (units.Count > 0 && "，。；：！？、）》】”’".Contains(next, StringComparison.Ordinal))
                        units[^1] += next;
                    else units.Add(next);
                }
                var line = new StringBuilder();
                foreach (var next in units)
                {
                    if (line.Length > 0 && _graphics!.MeasureString(line.ToString() + next, _font).Width > width)
                    {
                        // Prefer a word boundary for Latin text, while allowing CJK and long paths to wrap.
                        var value = line.ToString();
                        var space = value.LastIndexOf(' ');
                        if (space > 0)
                        {
                            result.Add(value[..space]);
                            line.Clear().Append(value[(space + 1)..]);
                        }
                        else { result.Add(value); line.Clear(); }
                    }
                    line.Append(next);
                }
                result.Add(line.ToString());
            }
            return result.Count == 0 ? [""] : result;
        }

        public void Dispose() { _graphics?.Dispose(); _document.Dispose(); }
    }
}
