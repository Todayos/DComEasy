namespace DComEasy.App;

// Native owner-draw tabs still paint classic raised edges outside DrawItem.
// Paint the entire strip so those edges cannot leak into the flat tab design.
internal sealed class ThemedTabControl : TabControl
{
    internal ThemedTabControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(UiTheme.Surface);
        using var border = new Pen(UiTheme.GridLine);
        var bottom = TabCount == 0 ? 0 : GetTabRect(0).Bottom;
        e.Graphics.DrawLine(border, 0, bottom, Width, bottom);
        for (var index = 0; index < TabCount; index++)
        {
            using var args = new DrawItemEventArgs(e.Graphics, Font, GetTabRect(index), index,
                index == SelectedIndex ? DrawItemState.Selected : DrawItemState.None);
            OnDrawItem(args);
        }
        base.OnPaint(e);
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }
}
