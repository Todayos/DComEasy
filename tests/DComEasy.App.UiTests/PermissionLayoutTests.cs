using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckPermissionLayout()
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
            Field<TabControl>(form, "MainTabs").SelectedIndex = 1;
            foreach (var language in new[] { "en-US", "zh-CN", "en-US" })
            {
                SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
                Check(Field<Label>(form, "_inspectionDetailNameLabel").Text == UiText.Get("App.Inspection.PendingConclusion")
                    && Field<Label>(form, "_inspectionDetailStatusLabel").Text.Length == 0,
                    $"{language}: pending diagnostic conclusion must follow the selected language");
                foreach (var button in Descendants(form).OfType<Button>()
                             .Where(button => button.Text == UiText.Get("App.Nodes.Refresh")))
                {
                    var textWidth = TextRenderer.MeasureText(button.Text, button.Font, Size.Empty,
                        TextFormatFlags.SingleLine).Width;
                    Check(button.Width - 42 >= textWidth,
                        $"{language}/{button.Name}: refresh text must fit beside its icon (width={button.Width}, text={textWidth})");
                }
                form.Size = new Size(1920, 1028);
                Application.DoEvents();
                var grid = Field<DataGridView>(form, "PermissionsGrid");
                var columns = grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).ToArray();
                Check(columns.Sum(c => c.Width) <= grid.ClientSize.Width,
                    $"{language}: wide permission table must fit (columns={columns.Sum(c => c.Width)}, client={grid.ClientSize.Width})");
                var status = grid.Columns["PermissionStatus"]!;
                Check(grid.GetColumnDisplayRectangle(status.Index, false).Right <= grid.ClientSize.Width,
                    $"{language}: full status column must be visible");
                foreach (var column in columns)
                {
                    var style = column.HeaderCell.InheritedStyle;
                    var measured = TextRenderer.MeasureText(column.HeaderText, style.Font ?? grid.Font,
                        new Size(column.Width - style.Padding.Horizontal - 6, int.MaxValue),
                        TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                    Check(measured.Height <= grid.ColumnHeadersHeight - style.Padding.Vertical - 2,
                        $"{language}/{column.Name}: wrapped header must not be clipped");
                }
                form.Size = new Size(1180, 760);
                Application.DoEvents();
                Check(columns.Sum(c => c.Width) <= grid.ClientSize.Width ||
                      grid.ScrollBars is ScrollBars.Horizontal or ScrollBars.Both,
                    $"{language}: narrow table overflow must be reachable");
                form.Size = new Size(1920, 1028);
                Field<TabControl>(form, "MainTabs").SelectedIndex = 0;
                Application.DoEvents();
                var suggestions = Descendants(form).Single(control => control.Name == "InspectionSuggestedActionsBody");
                Check(suggestions.Controls.Count == 3 && suggestions.Controls.Cast<Control>()
                        .All(paragraph => paragraph.Bottom <= suggestions.ClientSize.Height),
                    $"{language}: all three suggested actions must be fully visible");
                Field<TabControl>(form, "MainTabs").SelectedIndex = 1;
            }
        }
        finally { form.Hide(); UiText.Select(previous); }
    }
}
