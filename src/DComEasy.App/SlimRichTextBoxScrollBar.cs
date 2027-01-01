using System.Runtime.InteropServices;

namespace DComEasy.App;

internal sealed class SlimRichTextBoxScrollBar : Control
{
    private const int EmGetLineCount = 0x00BA;
    private const int EmGetFirstVisibleLine = 0x00CE;
    private const int EmLineScroll = 0x00B6;
    private const int WmVScroll = 0x0115;
    private const int SbBottom = 7;

    private readonly RichTextBox _textBox;
    private bool _dragging;
    private bool _hoveringThumb;
    private int _dragOffset;
    private int _wheelDelta;

    internal SlimRichTextBoxScrollBar(RichTextBox textBox)
    {
        _textBox = textBox;
        Name = textBox.Name + "SlimScrollBar";
        AccessibleRole = AccessibleRole.ScrollBar;
        BackColor = UiTheme.Surface;
        Cursor = Cursors.Hand;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        MinimumSize = new Size(10, 0);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);

        _textBox.VScroll += TextBoxScrolled;
        _textBox.TextChanged += TextBoxChanged;
        _textBox.SizeChanged += TextBoxChanged;
        _textBox.FontChanged += TextBoxChanged;
        _textBox.MouseWheel += TextBoxMouseWheel;
    }

    private int TotalLines => _textBox.IsHandleCreated
        ? Math.Max(1, (int)SendMessage(_textBox.Handle, EmGetLineCount, IntPtr.Zero, IntPtr.Zero))
        : 1;

    private int VisibleLines
    {
        get
        {
            var lineHeight = Math.Max(1, _textBox.Font.Height);
            if (_textBox.IsHandleCreated)
            {
                if (FirstVisibleLine == 0 && _textBox.TextLength > 0)
                {
                    var last = _textBox.GetPositionFromCharIndex(_textBox.TextLength - 1);
                    if (last.Y >= 0 && last.Y + lineHeight <= _textBox.ClientSize.Height) return TotalLines;
                }
                var first = _textBox.GetFirstCharIndexFromLine(FirstVisibleLine);
                var next = _textBox.GetFirstCharIndexFromLine(FirstVisibleLine + 1);
                if (first >= 0 && next >= 0)
                    lineHeight = Math.Max(lineHeight, _textBox.GetPositionFromCharIndex(next).Y
                        - _textBox.GetPositionFromCharIndex(first).Y);
            }
            return Math.Clamp(_textBox.ClientSize.Height / lineHeight, 1, TotalLines);
        }
    }

    private int FirstVisibleLine => _textBox.IsHandleCreated
        ? Math.Max(0, (int)SendMessage(_textBox.Handle, EmGetFirstVisibleLine, IntPtr.Zero, IntPtr.Zero))
        : 0;

    private Rectangle TrackBounds
    {
        get
        {
            var trackWidth = Math.Max(4, 6 * DeviceDpi / 96);
            return new Rectangle((Width - trackWidth) / 2, 8, trackWidth, Math.Max(0, Height - 16));
        }
    }

    private Rectangle ThumbBounds
    {
        get
        {
            var track = TrackBounds;
            var layout = SlimScrollBarLayout.ThumbBounds(track.Height, TotalLines, VisibleLines,
                FirstVisibleLine, Math.Max(20, 24 * DeviceDpi / 96));
            return new Rectangle(track.X, track.Y + layout.Offset, track.Width, layout.Length);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var track = TrackBounds;
        if (track.Width <= 0 || track.Height <= 0 || TotalLines <= VisibleLines) return;
        using var trackPath = ThemedButton.CreateRoundedPath(track, Math.Max(1, track.Width / 2));
        using var trackBrush = new SolidBrush(UiTheme.SurfaceRaised);
        e.Graphics.FillPath(trackBrush, trackPath);
        var thumb = ThumbBounds;
        using var thumbPath = ThemedButton.CreateRoundedPath(thumb, Math.Max(1, thumb.Width / 2));
        using var thumbBrush = new SolidBrush(_dragging
            ? UiTheme.MutedText
            : _hoveringThumb ? UiTheme.FaintText : UiTheme.BorderStrong);
        e.Graphics.FillPath(thumbBrush, thumbPath);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || TotalLines <= VisibleLines) return;
        var thumb = ThumbBounds;
        _dragOffset = thumb.Contains(e.Location) ? e.Y - thumb.Top : thumb.Height / 2;
        if (!thumb.Contains(e.Location)) ScrollToThumbTop(e.Y - _dragOffset);
        _dragging = true;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            ScrollToThumbTop(e.Y - _dragOffset);
            return;
        }
        var hovering = TotalLines > VisibleLines && ThumbBounds.Contains(e.Location);
        if (hovering == _hoveringThumb) return;
        _hoveringThumb = hovering;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_dragging || !_hoveringThumb) return;
        _hoveringThumb = false;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left || !_dragging) return;
        _dragging = false;
        Capture = false;
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture) _dragging = false;
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ScrollWheel(e);
    }

    internal void ScrollWheel(MouseEventArgs e)
    {
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
        var lines = SystemInformation.MouseWheelScrollLines;
        if (lines == 0 || TotalLines <= VisibleLines) return;
        _wheelDelta += e.Delta;
        var notches = _wheelDelta / SystemInformation.MouseWheelScrollDelta;
        _wheelDelta %= SystemInformation.MouseWheelScrollDelta;
        if (notches == 0) return;
        var step = lines < 0 ? VisibleLines : lines;
        SetFirstVisibleLine(FirstVisibleLine - notches * step);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _textBox.VScroll -= TextBoxScrolled;
            _textBox.TextChanged -= TextBoxChanged;
            _textBox.SizeChanged -= TextBoxChanged;
            _textBox.FontChanged -= TextBoxChanged;
            _textBox.MouseWheel -= TextBoxMouseWheel;
        }
        base.Dispose(disposing);
    }

    private void TextBoxScrolled(object? sender, EventArgs e) => Invalidate();
    private void TextBoxChanged(object? sender, EventArgs e) => Invalidate();
    private void TextBoxMouseWheel(object? sender, MouseEventArgs e) => ScrollWheel(e);

    private void ScrollToThumbTop(int thumbTop)
    {
        var track = TrackBounds;
        var thumb = ThumbBounds;
        var requested = SlimScrollBarLayout.FirstVisibleRow(thumbTop - track.Top, track.Height,
            thumb.Height, TotalLines, VisibleLines);
        SetFirstVisibleLine(requested);
    }

    private void SetFirstVisibleLine(int requested)
    {
        var delta = Math.Max(0, requested) - FirstVisibleLine;
        if (delta == 0) return;
        // Mixed font sizes make the last page taller than the estimated line count.
        if (delta > 0 && requested >= TotalLines - VisibleLines)
            SendMessage(_textBox.Handle, WmVScroll, new IntPtr(SbBottom), IntPtr.Zero);
        else
            SendMessage(_textBox.Handle, EmLineScroll, IntPtr.Zero, new IntPtr(delta));
        Invalidate();
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
}

internal static class SlimRichTextBoxHost
{
    internal static TableLayoutPanel Create(RichTextBox textBox)
    {
        var host = new TableLayoutPanel
        {
            Name = textBox.Name + "SlimScrollHost",
            BackColor = UiTheme.Surface,
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            RowCount = 1
        };
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        host.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 16F));
        host.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        host.Controls.Add(textBox, 0, 0);
        host.Controls.Add(new SlimRichTextBoxScrollBar(textBox), 1, 0);
        return host;
    }
}
