using DComEasy.App;
using DComEasy.Core.Localization;
using System.Globalization;

internal static partial class Program
{
    private static void CheckGridContentPriority(string? screenshots = null)
    {
        var previous = UiText.Culture.Name;
        try
        {
            foreach (var language in new[] { "zh-CN", "en-US" })
            {
                using var form = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(),
                    languagePreferencePath: Path.Combine(Path.GetTempPath(), "DComEasy.ColumnTests", "language.txt"),
                    initialUiCulture: CultureInfo.GetCultureInfo(language));
                form.Show();
                Size WindowSize(int width, int height) => new(
                    (int)Math.Ceiling(width * form.DeviceDpi / 96d),
                    (int)Math.Ceiling(height * form.DeviceDpi / 96d));
                var snapshot = Snapshot();
                form.ShowInspection(snapshot with { DcomRolePermissions = snapshot.DcomConfigurationPermissions });
                foreach (var (gridName, fixedNames, contentNames, page) in new[]
                {
                    ("InspectionGrid", new[] { "InspectionStatus" }, new[] { "InspectionName", "InspectionValue" }, 0),
                    ("DcomRolePermissionsGrid", new[] { "RoleArea" }, new[] { "RolePrincipal", "RoleLocalAccess" }, 0),
                    ("PermissionsGrid", new[] { "PermissionArea" }, new[] { "Principal", "LocalAccess" }, 1)
                })
                {
                    Field<TabControl>(form, "MainTabs").SelectedIndex = page;
                    var grid = Field<DataGridView>(form, gridName);
                    form.Size = WindowSize(1180, 760);
                    Application.DoEvents();
                    var compactWidths = fixedNames.Select(name => grid.Columns[name]!.Width).ToArray();
                    var contentWidths = contentNames.Select(name => grid.Columns[name]!.Width).ToArray();
                    SaveThemeScreenshot(form, screenshots, $"{language}-{gridName}-1180");
                    // The wide viewport must have room beyond the readable column minimums.
                    form.Size = WindowSize(1600, 900);
                    Application.DoEvents();
                    Check(compactWidths.SequenceEqual(fixedNames.Select(name => grid.Columns[name]!.Width)),
                        $"{language}/{gridName}: fixed labels must not consume extra width when the window grows");
                    Check(contentNames.Select((name, index) => grid.Columns[name]!.Width >= contentWidths[index]).All(keptWidth => keptWidth),
                        $"{language}/{gridName}: detected values and editable permissions must not shrink when the window grows");
                    var visibleColumns = grid.Columns.Cast<DataGridViewColumn>().Where(column => column.Visible).ToArray();
                    var visibleWidth = visibleColumns.Sum(column => column.Width);
                    Check(visibleColumns.All(column => column.Width >= column.MinimumWidth)
                          && visibleWidth >= grid.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4,
                        $"{language}/{gridName}: columns must retain readable minimums and fill the usable table width " +
                        $"(client={grid.ClientSize.Width}, columns={visibleWidth})");
                    if (gridName != "InspectionGrid")
                        Check(fixedNames.Sum(name => grid.Columns[name]!.Width) < grid.ClientSize.Width / 4,
                            $"{language}/{gridName}: fixed classifications must occupy less than a quarter of a wide table");
                    foreach (DataGridViewColumn column in grid.Columns)
                    {
                        if (!column.Visible) continue;
                        var style = column.HeaderCell.InheritedStyle;
                        var width = column.Width - style.Padding.Horizontal - 6;
                        var height = TextRenderer.MeasureText(column.HeaderText, style.Font ?? grid.Font,
                            new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                        Check(height <= grid.ColumnHeadersHeight - style.Padding.Vertical - 2,
                            $"{language}/{gridName}/{column.Name}: complete header must fit without clipping");
                    }
                    SaveThemeScreenshot(form, screenshots, $"{language}-{gridName}-1600");
                }
            }
        }
        finally { UiText.Select(previous); }
    }
}
