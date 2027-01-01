using System.Reflection;

internal static partial class Program
{
    private static void CheckSummaryValueRendering(string? screenshotPath = null)
    {
        using var form = new NonActivatingMainForm
        {
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000), Size = new Size(1672, 941)
        };
        form.Show();
        Application.DoEvents();
        var strip = Descendants(form).Single(c => c.GetType().Name == "InspectionSummaryStrip");
        if (screenshotPath is not null)
        {
            strip.GetType().GetMethod("SetCounts", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(strip,
                [new DateTimeOffset(2026, 9, 16, 13, 2, 23, TimeSpan.FromHours(8)), 29, 1, 0, 32]);
            using var screenshot = new Bitmap(strip.Width, strip.Height);
            strip.DrawToBitmap(screenshot, strip.ClientRectangle);
            screenshot.Save(screenshotPath, System.Drawing.Imaging.ImageFormat.Png);
        }
        var draw = strip.GetType().GetMethod("DrawMetric", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var drawText = strip.GetType().GetMethod("DrawTextMetric", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var clockIcon = Enum.Parse(drawText.GetParameters()[2].ParameterType, "Clock");
        foreach (var fontSize in new[] { 11f, 13.75f, 16.5f, 22f })
        {
            using var font = new Font(strip.Font.FontFamily, fontSize, FontStyle.Bold);
            strip.Font = font;
            foreach (var text in new[] { "29", "32", "1", "0", "1234567890", "2026-09-16 13:02:23" })
            {
                using var actual = new Bitmap(400, 140);
                using var reference = new Bitmap(400, 140);
                using (var graphics = Graphics.FromImage(actual))
                {
                    graphics.Clear(Color.White);
                    if (int.TryParse(text, out var number))
                        draw.Invoke(strip, [graphics, new Rectangle(0, 0, 400, 120), Color.Green, Enum.Parse(draw.GetParameters()[3].ParameterType, "Check"), "", number]);
                    else
                        drawText.Invoke(strip, [graphics, new Rectangle(0, 0, 400, 120), clockIcon, "", text]);
                }
                using (var graphics = Graphics.FromImage(reference))
                {
                    graphics.Clear(Color.White);
                    graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    using var brush = new SolidBrush(Color.FromArgb(15, 29, 55));
                    using var format = new StringFormat(StringFormat.GenericTypographic)
                    {
                        FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip
                    };
                    graphics.DrawString(text, font, brush, new PointF(45, 20), format);
                }
                static (int Pixels, int Height) Ink(Bitmap bitmap)
                {
                    var count = 0;
                    var top = bitmap.Height;
                    var bottom = -1;
                    for (var y = 0; y < bitmap.Height; y++)
                    for (var x = 45; x < bitmap.Width; x++)
                    {
                        var p = bitmap.GetPixel(x, y);
                        if (p.R >= 100 || p.G >= 110 || p.B >= 120) continue;
                        count++;
                        top = Math.Min(top, y);
                        bottom = Math.Max(bottom, y);
                    }
                    return (count, bottom - top + 1);
                }
                var measured = Ink(actual);
                var expected = Ink(reference);
                Console.WriteLine($"{fontSize}pt/{text}: actual={measured}, reference={expected}");
                Check(measured == expected,
                    $"{fontSize}pt/{text}: summary digits must match rendering with ample height");
            }
        }
        form.Hide();
    }
}
