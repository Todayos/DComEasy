using System.Runtime.InteropServices;
using DComEasy.App;

internal static partial class Program
{
    private static void CheckMainWindowBorder(MainForm form, string? screenshots)
    {
        var originalBounds = form.Bounds;
        var originalState = form.WindowState;
        try
        {
            foreach (var state in new[] { FormWindowState.Normal, FormWindowState.Maximized, FormWindowState.Normal })
            {
                form.WindowState = state;
                if (state == FormWindowState.Normal)
                    form.Size = new Size(1180, 760);
                Application.DoEvents();
                using var frame = new Bitmap(form.Width, form.Height);
                using (var graphics = Graphics.FromImage(frame))
                {
                    var deviceContext = graphics.GetHdc();
                    try
                    {
                        Check(PrintBorderWindow(form.Handle, deviceContext, 0),
                            $"{state}: native window capture must succeed on the isolated desktop");
                    }
                    finally { graphics.ReleaseHdc(deviceContext); }
                }
                var samples = new[]
                {
                    new Point(0, 0), new Point(frame.Width / 2, 0), new Point(frame.Width - 1, 0),
                    new Point(0, frame.Height / 2), new Point(frame.Width - 1, frame.Height / 2),
                    new Point(0, frame.Height - 1), new Point(frame.Width / 2, frame.Height - 1),
                    new Point(frame.Width - 1, frame.Height - 1)
                };
                var border = frame.GetPixel(0, frame.Height / 2);
                var surface = form.BackColor;
                var channels = new[] { border.R, border.G, border.B };
                Check(channels.Max() - channels.Min() <= 8
                    && surface.R - border.R is >= 8 and <= 40
                    && surface.G - border.G is >= 8 and <= 40
                    && surface.B - border.B is >= 8 and <= 40,
                    $"{state}: window outline must be neutral light gray, only slightly darker than the background (actual={border})");
                Check(samples.All(point => frame.GetPixel(point.X, point.Y).ToArgb() == border.ToArgb()),
                    $"{state}: the subtle window outline must remain visible on all edges and corners");
                var thickness = Math.Max(1, (int)Math.Round(form.DeviceDpi / 96F));
                Check(frame.GetPixel(frame.Width / 2, thickness).ToArgb() != border.ToArgb(),
                    $"{state}: the outline must remain a thin line rather than a heavy frame");
                var chrome = Field<Control>(form, "_windowChrome");
                Check(chrome.Left > 0 && chrome.Top > 0
                    && chrome.Right < form.ClientSize.Width,
                    $"{state}: caption buttons must remain inside the outline rather than covering it");
                foreach (var line in Descendants(form).Where(control => control.Name.StartsWith("WindowBorder", StringComparison.Ordinal)))
                    Check((int)SendGridMouseMessage(line.Handle, 0x0084, IntPtr.Zero, IntPtr.Zero) == -1,
                        $"{state}: the outline must not intercept mouse hit testing ({line.Name})");
                if (screenshots is not null)
                    frame.Save(Path.Combine(screenshots, $"window-border-{state}.png"));
            }
        }
        finally
        {
            form.WindowState = FormWindowState.Normal;
            form.Bounds = originalBounds;
            form.WindowState = originalState;
        }
    }

    [DllImport("user32.dll", EntryPoint = "PrintWindow")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PrintBorderWindow(IntPtr window, IntPtr deviceContext, uint flags);
}
