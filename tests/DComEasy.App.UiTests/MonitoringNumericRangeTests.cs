using System.Globalization;
using DComEasy.App.Monitoring;
using DComEasy.Core.Monitoring;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;

internal static partial class Program
{
    private static void CheckMonitoringExtremeNumericRanges(MonitoringEventSnapshot source)
    {
        var cases = new (string Name, double Threshold, double[] Values)[]
        {
            ("negative maximum threshold", -double.MaxValue, [0, 1, uint.MaxValue]),
            ("positive maximum threshold", double.MaxValue, [0, 1, uint.MaxValue]),
            ("full finite span", 0, [-double.MaxValue, 0, double.MaxValue]),
            ("equal positive maximum", double.MaxValue, [double.MaxValue, double.MaxValue, double.MaxValue]),
            ("equal negative maximum", -double.MaxValue, [-double.MaxValue, -double.MaxValue, -double.MaxValue]),
            ("equal huge value", 1e300, [1e300, 1e300, 1e300]),
            ("ordinary binary values", 1, [0, 1, 0])
        };
        foreach (var (name, threshold, values) in cases)
        {
            var batches = source.Batches.Select((batch, index) => batch with
            {
                Samples = [batch.Samples[0] with
                {
                    NumericValue = values[index], DisplayValue = values[index].ToString("R", CultureInfo.InvariantCulture)
                }]
            }).ToArray();
            var snapshot = source with
            {
                Points = [source.Points[0]], Batches = batches,
                Trigger = source.Trigger with
                {
                    Rule = source.Trigger.Rule with { Threshold = threshold }, TriggerSample = batches[1].Samples[0]
                }
            };
            Console.WriteLine("Checking numeric range: " + name);
            try { CheckExtremeNumericPdf(snapshot, name); }
            catch (Exception exception) { Failures.Add(name + " PDF: " + exception); }
            try { CheckExtremeNumericTrend(snapshot, name); }
            catch (Exception exception) { Failures.Add(name + " trend: " + exception); }
        }
    }

    private static void CheckExtremeNumericPdf(MonitoringEventSnapshot snapshot, string name)
    {
        var bytes = MonitoringPdfReport.Render(snapshot, CultureInfo.GetCultureInfo("en-US"));
        using var document = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(bytes),
            PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        var content = System.Text.Encoding.ASCII.GetString(document.Pages[^1].Contents.CreateSingleContent().Stream.Value);
        var invalidCoordinates = content.Contains("NaN") || content.Contains("Infinity");
        Check(!invalidCoordinates, name + ": PDF chart must not emit non-finite coordinates");
        if (invalidCoordinates) return; // Invalid numeric tokens can stall the PDF content parser.
        var operations = ContentReader.ReadContent(document.Pages[^1]).OfType<COperator>().ToArray();
        Check(operations.SelectMany(operation => operation.Operands).OfType<CReal>()
                .All(number => double.IsFinite(number.Value) && Math.Abs(number.Value) < 10000),
            name + ": PDF chart coordinates must remain finite and on the page");

        // Encode known invalid labels with the report font to inspect the actual PDF text runs.
        using var reference = new PdfDocument();
        var page = reference.AddPage();
        using (var graphics = XGraphics.FromPdfPage(page))
        {
            var font = new XFont("DComEasy Report Sans", 8, XFontStyleEx.Regular,
                new XPdfFontOptions(PdfFontEncoding.Unicode));
            foreach (var label in new[] { "NaN", "Infinity", "-Infinity", "∞", "-∞" })
                graphics.DrawString(label, font, XBrushes.Black, new XPoint(20, 20));
        }
        var invalidLabels = ContentReader.ReadContent(page).OfType<COperator>()
            .SelectMany(operation => operation.Operands).OfType<CString>().Select(text => text.Value).ToArray();
        var actualLabels = operations.SelectMany(operation => operation.Operands).OfType<CString>().Select(text => text.Value);
        Check(!actualLabels.Any(invalidLabels.Contains), name + ": PDF axes must not display NaN or infinity");
    }

    private static void CheckExtremeNumericTrend(MonitoringEventSnapshot snapshot, string name)
    {
        var draft = MonitoringTaskDraft.FromDefinition(Definition(snapshot.TaskId, name)) with
        {
            Points = snapshot.Points,
            Trigger = new(true, "A", NumericComparison.LessThan, snapshot.Trigger.Rule.Threshold)
        };
        using var chart = new MonitoringTrendControl { Size = new Size(720, 420) };
        chart.SetData(draft, snapshot.Batches);
        var (minimum, maximum) = (MonitoringNumericRange)typeof(MonitoringTrendControl)
            .GetMethod("ValueRange", PrivateInstance)!.Invoke(chart, null)!;
        var validRange = double.IsFinite(minimum) && double.IsFinite(maximum) && minimum < maximum;
        Check(validRange, name + ": trend range must be finite and non-degenerate");
        if (!validRange) return;
        chart.CreateControl();
        using var frame = new Bitmap(chart.Width, chart.Height);
        chart.DrawToBitmap(frame, new Rectangle(Point.Empty, frame.Size));
        var x = 90 + (chart.Width - 122) / 2;
        var color = chart.Series[0].Color.ToArgb();
        var rows = Enumerable.Range(16, chart.Height - 64 + 1)
            .Where(y => frame.GetPixel(x, y).ToArgb() == color).ToArray();
        Check(rows.Length > 0, name + ": the middle sample must be rendered inside the trend chart");
        if (rows.Length == 0) return;
        var y = Math.Min(rows[rows.Length / 2], chart.Height - 49);
        typeof(MonitoringTrendControl).GetMethod("ShowSample", PrivateInstance)!
            .Invoke(chart, [null, new MouseEventArgs(MouseButtons.None, 0, x, y, 0)]);
        var tip = Field<ToolTip>(chart, "_sampleTip").GetToolTip(chart) ?? string.Empty;
        Check(tip.Contains(snapshot.Batches[1].SampledAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff")),
            name + ": hovering the middle sample must select that sample");
    }
}
