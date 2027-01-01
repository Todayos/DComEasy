using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Localization;
using DComEasy.Core.Environment;

internal static partial class Program
{
    private static void CheckNetworkScopeWidth(string? screenshotDirectory)
    {
        using var form = new NonActivatingMainForm
        {
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000), Size = new Size(1920, 1028)
        };
        form.Show();
        Field<TabControl>(form, "MainTabs").SelectedIndex = 3;
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
            Application.DoEvents();
            var grid = Field<DataGridView>(form, "NetworkGrid");
            var scope = grid.Columns["NetworkScope"]!;
            var width = TextRenderer.MeasureText(UiText.Render(BackendText.B("Network.Target", "255.255.255.255"), ""),
                grid.DefaultCellStyle.Font, Size.Empty, TextFormatFlags.SingleLine).Width;
            Check(scope.Width >= width + grid.DefaultCellStyle.Padding.Horizontal + 8,
                language + ": full target IPv4 text fits the first column");
            Check(grid.Columns["NetworkValue"]!.FillWeight == 30F, "current result allocation is unchanged");
            Check(grid.Columns["NetworkDetail"]!.MinimumWidth >= 200, "explanation remains readable");
            var available = grid.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 2;
            var originalMinimums = grid.Columns.Cast<DataGridViewColumn>().Sum(c => c.MinimumWidth)
                - scope.MinimumWidth + 90;
            var originalExtra = Math.Max(0, available - originalMinimums);
            var expectedValueWidth = grid.Columns["NetworkValue"]!.MinimumWidth + (int)Math.Floor(originalExtra * 30.0 / 90);
            Check(grid.Columns["NetworkValue"]!.Width == expectedValueWidth,
                "added first-column space comes only from explanation, not current result");
            if (screenshotDirectory is not null)
            {
                typeof(MainForm).GetField("_networkItems", PrivateInstance)!.SetValue(form,
                    new InspectionItem[]
                    {
                        new(BackendText.B("Network.Target", "192.167.0.133"), "Ping", BackendText.B("Probe.PingReply", "192.167.0.133", 0), InspectionStatus.Passed, null),
                        new(BackendText.B("Network.Target", "192.167.0.133"), "TCP 135", BackendText.B("Probe.PortOpen"), InspectionStatus.Passed, null)
                    });
                typeof(MainForm).GetMethod("RenderNetworkResults", PrivateInstance)!.Invoke(form, null);
                Application.DoEvents();
                Directory.CreateDirectory(screenshotDirectory);
                using var bitmap = new Bitmap(grid.Width, grid.Height);
                grid.DrawToBitmap(bitmap, grid.ClientRectangle);
                bitmap.Save(Path.Combine(screenshotDirectory, "network-remote-" + language + ".png"));
            }
        }
        form.Hide();
    }
}
