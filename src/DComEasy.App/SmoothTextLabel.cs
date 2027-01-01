namespace DComEasy.App;

// Retain Label's layout, wrapping, accessibility and copy-menu behavior while
// drawing with the same font outlines as the diagnosis table.
internal sealed class SmoothTextLabel : Label
{
    internal SmoothTextLabel() => UseCompatibleTextRendering = true;

    protected override void OnPaint(PaintEventArgs e)
    {
        var state = e.Graphics.Save();
        try
        {
            e.Graphics.TextRenderingHint = UiTheme.TextRendering;
            base.OnPaint(e);
        }
        finally { e.Graphics.Restore(state); }
    }
}
