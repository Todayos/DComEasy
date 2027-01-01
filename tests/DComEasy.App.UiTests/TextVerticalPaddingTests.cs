using DComEasy.App;
using DComEasy.Core.Localization;

internal static partial class Program
{
    // Catches exact-line-height sizing and missing native edit top padding,
    // including text/font changes after the edit handle has been created.
    private static void CheckTextVerticalPadding()
    {
        using (var host = new PaddingTestForm
               {
                   ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
                   Location = new Point(-32000, -32000), Size = new Size(640, 240)
               })
        {
            var type = typeof(MainForm).Assembly.GetType("DComEasy.App.ContentHeightTextBox")!;
            using var text = (TextBox)Activator.CreateInstance(type, nonPublic: true)!;
            text.Width = 550;
            text.Text = "Initial text 32 / 29";
            host.Controls.Add(text);
            host.Show();
            Check(text.GetPositionFromCharIndex(0).Y >= 2,
                "selectable text needs top padding on its first display, before any text/font change");
            foreach (var size in new[] { 9.25f, 11f, 13.75f, 16.5f, 22f })
            {
                using var font = new Font(text.Font.FontFamily, size, FontStyle.Bold);
                text.Font = font;
                foreach (var sample in new[] { "已配置 32 / 29", "2026-09-16 13:02:23", "Review 32 items\r\n检查防火墙规则" })
                {
                    text.WordWrap = true;
                    text.Text = sample;
                    Application.DoEvents();
                    var lineHeight = TextRenderer.MeasureText(sample, font,
                        new Size(text.ClientSize.Width, int.MaxValue),
                        TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl).Height;
                    var inset = (int)Math.Ceiling(2 * text.DeviceDpi / 96d);
                    var textTop = text.GetPositionFromCharIndex(0).Y;
                    Check(text.Height >= lineHeight + inset * 2 && textTop >= inset
                          && textTop + lineHeight <= text.ClientSize.Height - inset,
                        $"{size}pt/{sample.Replace("\r\n", "/")}: selectable text needs top/bottom padding " +
                        $"(height={text.Height}, measured={lineHeight}, top={textTop})");
                    text.SelectAll();
                    Check(text.SelectedText == sample, "padded descriptions must retain native text selection");
                }
            }
            host.Hide();
        }

        var previous = UiText.Culture.Name;
        using var form = new NonActivatingMainForm
        {
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000), Size = new Size(1920, 1028)
        };
        try
        {
            form.Show();
            form.ShowInspection(Snapshot() with
            {
                DcomProtocols = [new("ncacn_ip_tcp", "TCP/IP", true), new("ncacn_http", "RPC over HTTP", false)]
            });
            foreach (var language in new[] { "zh-CN", "en-US" })
            {
                SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
                Field<TabControl>(form, "MainTabs").SelectedIndex = 3;
                Field<TabControl>(form, "_firewallTabs").SelectedIndex = 1;
                Application.DoEvents();
                var row = PortRows(form).First();
                var combo = Field<ComboBox>(row, "Protocol");
                var padding = (int)Math.Ceiling(2 * form.DeviceDpi / 96d) * 2;
                var optionHeight = TextRenderer.MeasureText("TCP", combo.Font, Size.Empty,
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Height;
                Check(combo.ItemHeight >= optionHeight + padding,
                    $"{language}: protocol dropdown needs text padding (item={combo.ItemHeight}, text={optionHeight})");
                Check(combo.Height <= combo.Parent!.ClientSize.Height,
                    $"{language}: padded dropdown must still fit the compact input shell");

                Field<TabControl>(form, "MainTabs").SelectedIndex = 1;
                Application.DoEvents();
                var grid = Field<DataGridView>(form, "ProtocolsGrid");
                grid.ClearSelection();
                grid.CurrentCell = null;
                var cell = grid.Rows[1].Cells["ProtocolCurrent"];
                var bounds = grid.GetCellDisplayRectangle(cell.ColumnIndex, cell.RowIndex, false);
                using var bitmap = new Bitmap(grid.Width, grid.Height);
                grid.DrawToBitmap(bitmap, grid.ClientRectangle);
                var badgeTop = bounds.Bottom;
                var badgeBottom = bounds.Top - 1;
                for (var y = Math.Max(0, bounds.Top); y < Math.Min(bitmap.Height, bounds.Bottom); y++)
                for (var x = Math.Max(0, bounds.Left); x < Math.Min(bitmap.Width, bounds.Right); x++)
                {
                    var pixel = bitmap.GetPixel(x, y);
                    // Include the antialiased edge of the pale blue badge,
                    // but not white cells, blue text or grey grid lines.
                    if (pixel.B == 255 && pixel.R is >= 234 and < 254 && pixel.G is >= 243 and < 254)
                    {
                        badgeTop = Math.Min(badgeTop, y);
                        badgeBottom = Math.Max(badgeBottom, y);
                    }
                }
                var measured = TextRenderer.MeasureText(Convert.ToString(cell.FormattedValue), grid.Font,
                    Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                Check(badgeBottom - badgeTop + 1 >= measured.Height + padding,
                    $"{language}: availability badge needs text padding (badge={badgeBottom - badgeTop + 1}, text={measured.Height})");
            }
        }
        finally { form.Hide(); UiText.Select(previous); }
    }

    private sealed class PaddingTestForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }
}
