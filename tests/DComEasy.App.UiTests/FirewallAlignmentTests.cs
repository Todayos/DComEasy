using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckFirewallAlignment()
    {
        var previous = UiText.Culture.Name;
        using var form = new NonActivatingMainForm
        {
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000), Size = new Size(1920, 1028)
        };
        try
        {
            form.Show();
            Field<TabControl>(form, "MainTabs").SelectedIndex = 3;
            var tabs = Field<TabControl>(form, "_firewallTabs");
            var add = Field<Button>(form, "FirewallAddButton");
            foreach (var page in new[] { 0, 1 })
            {
                tabs.SelectedIndex = page;
                add.PerformClick();
                RowSource(PortRows(form).Last()).Text = "192.168.100.16/28";
                add.PerformClick();
                foreach (var language in new[] { "zh-CN", "en-US" })
                foreach (var width in new[] { 1920, form.MinimumSize.Width })
                {
                    form.Width = width;
                    SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
                    Application.DoEvents();
                    var card = Field<TableLayoutPanel>(form, "_networkLayout").Parent!.Parent!;
                    var title = card.Controls.OfType<Label>().Single(c => c.Name == "SectionTitleLabel");
                    var icon = card.Controls.Cast<Control>().Single(c => c.GetType().Name == "AppIconControl");
                    Check(Math.Abs(title.Top + title.Height / 2d - icon.Top - icon.Height / 2d) <= 2,
                        $"{language} {width}: local firewall heading must align with its shield icon");
                    var columns = Descendants(form).OfType<TableLayoutPanel>().Single(c => c.Name == "FirewallHeaders");
                    Check(PortRows(form).Count() == 3, "compare saved, filled and empty rules");
                    foreach (var row in PortRows(form))
                    {
                        void Aligned(Control c, int index, int inset = 0)
                        {
                            var header = columns.GetControlFromPosition(index, 0)!;
                            Check(Math.Abs(c.PointToScreen(Point.Empty).X + inset - header.PointToScreen(Point.Empty).X
                                - header.Padding.Left - 4) <= 1, $"{language} {width} column {index}: header and content must align");
                            Check(Math.Abs(c.PointToScreen(new Point(0, c.Height / 2)).Y
                                - row.PointToScreen(new Point(0, row.Height / 2)).Y) <= 2, "controls must be vertically centered");
                        }
                        Aligned(RowSource(row), 0);
                        if (page == 1) Aligned(RowProtocol(row), 1, 2);
                        Aligned(RowPort(row), 2);
                        var action = RowAction(row);
                        var header = columns.GetControlFromPosition(4, 0)!;
                        Check(Math.Abs(action.PointToScreen(new Point(action.Width / 2, 0)).X -
                            header.PointToScreen(new Point(header.Width / 2, 0)).X) <= 2,
                            "operation header and row actions must have the same center");
                        Check(action.Height == RowSource(row).Parent!.Height, "row actions and fields must have matching heights");
                    }
                }
            }
        }
        finally { form.Hide(); UiText.Select(previous); }
    }
}
