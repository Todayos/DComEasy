using System.ComponentModel;

namespace DComEasy.App;

internal sealed class ThemedToolTip : ToolTip
{
    private const int HorizontalPadding = 10;
    private const int VerticalPadding = 7;
    private const TextFormatFlags TextFlags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix
        | TextFormatFlags.NoPadding;

    internal ThemedToolTip(IContainer components) : base(components)
    {
        OwnerDraw = true;
        ShowAlways = true;
        InitialDelay = 400;
        ReshowDelay = 150;
        AutoPopDelay = 10000;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.MutedText;
        Popup += (_, e) =>
        {
            var scale = (e.AssociatedControl?.DeviceDpi ?? 96) / 96f;
            var horizontalPadding = (int)Math.Round(HorizontalPadding * scale);
            var verticalPadding = (int)Math.Round(VerticalPadding * scale);
            using var font = UiTheme.BodyFont();
            var measured = TextRenderer.MeasureText(GetToolTip(e.AssociatedControl) ?? string.Empty,
                font, new Size((int)Math.Round(300 * scale), int.MaxValue), TextFlags);
            e.ToolTipSize = new Size(measured.Width + horizontalPadding * 2,
                measured.Height + verticalPadding * 2);
        };
        Draw += (_, e) =>
        {
            var scale = (e.AssociatedControl?.DeviceDpi ?? 96) / 96f;
            var horizontalPadding = (int)Math.Round(HorizontalPadding * scale);
            var verticalPadding = (int)Math.Round(VerticalPadding * scale);
            using var background = new SolidBrush(UiTheme.Surface);
            using var border = new Pen(UiTheme.BorderStrong);
            e.Graphics.FillRectangle(background, e.Bounds);
            e.Graphics.DrawRectangle(border, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
            var textBounds = new Rectangle(
                e.Bounds.Left + horizontalPadding,
                e.Bounds.Top + verticalPadding,
                Math.Max(0, e.Bounds.Width - horizontalPadding * 2),
                Math.Max(0, e.Bounds.Height - verticalPadding * 2));
            using var font = UiTheme.BodyFont();
            TextRenderer.DrawText(e.Graphics, e.ToolTipText, font, textBounds, UiTheme.MutedText, TextFlags);
        };
    }

    // Label/DataGridView create their own system-font tooltips. Supplying a
    // tooltip through the public API suppresses Label's built-in one without
    // changing its ellipsis painting, mouse events or copy menu.
    internal static void AttachAutomatic(Control root, IContainer components)
    {
        var tip = new ThemedToolTip(components);
        var attached = new HashSet<Control>();
        tip.Popup += (_, e) =>
        {
            if (e.AssociatedControl is not Label label) return;
            var preferred = label.GetPreferredSize(label.ClientSize);
            e.Cancel = !label.AutoEllipsis || (preferred.Width <= label.ClientSize.Width
                && preferred.Height <= label.ClientSize.Height);
        };
        Attach(root);

        void Attach(Control control)
        {
            if (!attached.Add(control)) return;
            control.ControlAdded += (_, e) => { if (e.Control is { } child) Attach(child); };
            control.Disposed += (_, _) => attached.Remove(control);
            if (control is Label { AutoEllipsis: true } label)
            {
                tip.SetToolTip(label, label.Text);
                label.TextChanged += (_, _) => tip.SetToolTip(label, label.Text);
            }
            if (control is DataGridView grid)
            {
                grid.ShowCellToolTips = false;
                if (grid is TextSelectableDataGridView selectable)
                    grid.CellMouseMove += (_, e) =>
                    {
                        if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
                        var cell = grid[e.ColumnIndex, e.RowIndex];
                        if (!TextSelectableDataGridView.IsSuggestion(cell)) return;
                        var overLink = selectable.HoveredSuggestion == cell;
                        var hasHint = !string.IsNullOrEmpty(tip.GetToolTip(grid));
                        if (overLink == hasHint) return;
                        var hint = overLink ? cell.ToolTipText : string.Empty;
                        if (overLink && cell.PreferredSize.Width > cell.Size.Width)
                            hint += Environment.NewLine + cell.FormattedValue;
                        tip.SetToolTip(grid, hint);
                    };
                grid.CellMouseEnter += (_, e) =>
                {
                    if (e.ColumnIndex < 0 || e.ColumnIndex >= grid.Columns.Count || e.RowIndex >= grid.Rows.Count) return;
                    var cell = e.RowIndex < 0 ? grid.Columns[e.ColumnIndex].HeaderCell : grid[e.ColumnIndex, e.RowIndex];
                    if (TextSelectableDataGridView.IsSuggestion(cell)) return;
                    var text = cell.ToolTipText;
                    if (string.IsNullOrEmpty(text) && cell is DataGridViewTextBoxCell or DataGridViewColumnHeaderCell)
                    {
                        var bounds = grid.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, false);
                        if (cell.PreferredSize.Width > bounds.Width || cell.PreferredSize.Height > bounds.Height)
                            text = Convert.ToString(e.RowIndex < 0 ? cell.Value : cell.FormattedValue);
                    }
                    tip.SetToolTip(grid, text);
                };
                grid.CellMouseLeave += (_, _) => tip.SetToolTip(grid, null);
            }
            foreach (Control child in control.Controls) Attach(child);
        }
    }
}
