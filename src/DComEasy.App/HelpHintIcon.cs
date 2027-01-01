using DComEasy.Core.Localization;
using System.Drawing.Drawing2D;

namespace DComEasy.App;

internal sealed class HelpHintIcon : Control
{
    private bool _hovered;
    private readonly Bitmap _icon;

    internal HelpHintIcon()
    {
        using var stream = typeof(HelpHintIcon).Assembly.GetManifestResourceStream("DComEasy.App.QuestionFilled.png")
            ?? throw new InvalidOperationException(UiText.Get("App.HelpHintIcon.ElementPlusHelpIconResourceIsMissing"));
        using var image = Image.FromStream(stream);
        _icon = new Bitmap(image);
        Size = new Size(24, 24);
        ForeColor = UiTheme.MutedText;
        Cursor = Cursors.Default;
        AccessibleRole = AccessibleRole.StaticText;
        TabStop = false;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var size = (int)Math.Round(16 * DeviceDpi / 96f);
        var bounds = new Rectangle((Width - size) / 2, (Height - size) / 2, size, size);
        var color = _hovered ? UiTheme.Text : ForeColor;
        using var attributes = new System.Drawing.Imaging.ImageAttributes();
        attributes.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix
        {
            Matrix00 = color.R / 255f, Matrix11 = color.G / 255f, Matrix22 = color.B / 255f
        });
        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        e.Graphics.DrawImage(_icon, bounds, 0, 0, _icon.Width, _icon.Height, GraphicsUnit.Pixel, attributes);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _icon.Dispose();
        base.Dispose(disposing);
    }
}
