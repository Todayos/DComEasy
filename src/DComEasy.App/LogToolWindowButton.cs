namespace DComEasy.App;

internal sealed class LogToolWindowButton : Button
{
    private bool _hover;
    private bool _expanded;
    [System.ComponentModel.DefaultValue(false)]
    internal bool Expanded
    {
        get => _expanded;
        set { _expanded = value; Invalidate(); }
    }

    internal LogToolWindowButton()
    {
        AutoSize = false;
        Size = new Size(24, 24);
        Margin = Padding.Empty;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.PushButton;
        // Standard buttons switch to native rendering when .NET dark mode creates
        // their handles, disabling UserPaint and hiding our notebook glyph.
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        BackColor = UiTheme.Window;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if (_hover || Focused || Expanded)
        {
            using var background = new SolidBrush(Expanded ? UiTheme.NavigationSelected : UiTheme.SecondaryHover);
            using var path = ThemedButton.CreateRoundedPath(new RectangleF(1, 1, Width - 2, Height - 2), 4);
            g.FillPath(background, path);
        }
        // A compact chevron communicates that the activity panel expands.
        var scale = DeviceDpi / 96f;
        var centerX = Width / 2f;
        var centerY = Height / 2f;
        using var pen = new Pen(Expanded ? UiTheme.NavigationText : _hover ? UiTheme.Text : UiTheme.MutedText, scale * 1.8f)
        {
            StartCap = System.Drawing.Drawing2D.LineCap.Round,
            EndCap = System.Drawing.Drawing2D.LineCap.Round
        };
        var direction = Expanded ? -1 : 1;
        g.DrawLine(pen, centerX - 6 * scale, centerY - 3 * direction * scale, centerX, centerY + 3 * direction * scale);
        g.DrawLine(pen, centerX, centerY + 3 * direction * scale, centerX + 6 * scale, centerY - 3 * direction * scale);
    }
}
