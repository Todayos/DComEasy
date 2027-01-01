using DComEasy.Core.Environment;

namespace DComEasy.App;

// Keeps inspection rows selectable/copyable while painting the category bands of the workbench design.
internal sealed class GroupedInspectionGridView : TextSelectableDataGridView
{
    private readonly Dictionary<int, (string Title, int Count)> _groups = [];
    private readonly Font _groupFont = UiTheme.CreateFont(11.25F, FontStyle.Bold, GraphicsUnit.Point);
    private const int GroupHeight = 46;

    internal void ConfigureGroups(IReadOnlyList<InspectionItem> items, Func<InspectionItem, string> title)
    {
        _groups.Clear();
        for (var index = 0; index < items.Count;)
        {
            var category = title(items[index]);
            var end = index + 1;
            while (end < items.Count && title(items[end]) == category) end++;
            _groups[index] = (category, end - index);
            index = end;
        }
        for (var index = 0; index < Rows.Count; index++)
            Rows[index].Height = _groups.ContainsKey(index) ? 100 : 54;
        Invalidate();
    }

    protected override Rectangle GetTextBounds(DataGridViewCell cell)
    {
        var bounds = base.GetTextBounds(cell);
        if (_groups.ContainsKey(cell.RowIndex))
        {
            bounds.Y += GroupHeight;
            bounds.Height = Math.Max(0, bounds.Height - GroupHeight);
        }
        if (cell.OwningColumn?.Name is "InspectionName" or "InspectionStatus")
        {
            bounds.X += 32;
            bounds.Width = Math.Max(0, bounds.Width - 32);
        }
        return bounds;
    }

    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        base.OnCellPainting(e);
        if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.Graphics is null) return;
        var column = Columns[e.ColumnIndex].Name;
        var cellBounds = GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, true);
        if (cellBounds.IsEmpty) return;
        var groupOffset = _groups.ContainsKey(e.RowIndex) ? GroupHeight : 0;
        var iconBounds = new Rectangle(cellBounds.X + 12, cellBounds.Y + groupOffset +
            Math.Max(0, (cellBounds.Height - groupOffset - 24) / 2), 24, 24);
        if (column == "InspectionName")
        {
            var item = Rows[e.RowIndex].Tag as InspectionItem;
            var icon = item?.CategoryId.ToUpperInvariant() switch
            {
                "DCOM" => AppIcon.Settings, "WINDOWS" => AppIcon.Computer,
                "OPC" => AppIcon.Server, _ => AppIcon.Document
            };
            AppIcons.Draw(e.Graphics, icon, iconBounds, UiTheme.Accent, 18);
        }
        else if (column == "InspectionStatus" && Rows[e.RowIndex].Tag is InspectionItem statusItem)
        {
            var (color, symbol) = statusItem.Status switch
            {
                InspectionStatus.Passed => (UiTheme.Success, "✓"),
                InspectionStatus.Warning => (UiTheme.Amber, "!"),
                InspectionStatus.Failed => (UiTheme.Red, "×"),
                InspectionStatus.Information => (UiTheme.Accent, "i"),
                _ => (UiTheme.MutedText, "i")
            };
            using var brush = new SolidBrush(color);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.FillEllipse(brush, iconBounds.X + 2, iconBounds.Y + 2, 20, 20);
            using var font = UiTheme.CreateFont(9F, FontStyle.Bold, GraphicsUnit.Point);
            TextRenderer.DrawText(e.Graphics, symbol, font, iconBounds, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        if (_groups.TryGetValue(e.RowIndex, out var group))
        {
            var band = new Rectangle(cellBounds.Left, cellBounds.Top, cellBounds.Width, GroupHeight);
            using var background = new SolidBrush(UiTheme.SurfaceRaised);
            e.Graphics.FillRectangle(background, band);
            using var border = new Pen(UiTheme.Border);
            e.Graphics.DrawLine(border, band.Left, band.Bottom - 1, band.Right, band.Bottom - 1);
            if (column == "InspectionName")
            {
                var caption = $"⌄   {group.Title}  ({group.Count})";
                TextRenderer.DrawText(e.Graphics, caption, _groupFont,
                    new Rectangle(band.Left + 16, band.Top, Math.Max(0, band.Width - 20), band.Height), UiTheme.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }
}
