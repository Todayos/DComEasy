using System.Runtime.InteropServices;

namespace DComEasy.App;

// Keep native text selection/copy while allowing a table-layout cell to center
// the text itself, rather than a taller, top-aligned edit control.
internal sealed class ContentHeightTextBox : TextBox
{
    internal ContentHeightTextBox()
    {
        Multiline = true;
        AutoSize = false;
        ReadOnly = true;
        BorderStyle = BorderStyle.None;
        Anchor = AnchorStyles.Left | AnchorStyles.Right;
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        FitHeight();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        FitHeight();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        FitHeight();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        FitHeight();
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        FitHeight();
    }

    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        // Native edit resizing/font setup can reset the formatting rectangle
        // after WinForms raises its managed size/font events.
        if (message.Msg is 0x0005 /* WM_SIZE */ or 0x0030 /* WM_SETFONT */)
            ApplyTextPadding();
    }

    private void FitHeight()
    {
        var measured = TextRenderer.MeasureText(string.IsNullOrEmpty(Text) ? " " : Text,
            Font, new Size(Math.Max(1, ClientSize.Width), int.MaxValue),
            (WordWrap ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine)
            | TextFormatFlags.NoPadding | TextFormatFlags.TextBoxControl);
        var inset = (int)Math.Ceiling(2 * DeviceDpi / 96d);
        var height = measured.Height + inset * 2;
        if (Height != height) Height = height;
        ApplyTextPadding();
    }

    private void ApplyTextPadding()
    {
        if (!IsHandleCreated) return;
        var inset = (int)Math.Ceiling(2 * DeviceDpi / 96d);

        // Padding alone is ignored by the native edit control. Inset its actual
        // formatting rectangle so the extra height is shared above and below.
        var rectangle = new TextRectangle
        {
            Left = 0, Top = inset, Right = ClientSize.Width, Bottom = ClientSize.Height - inset
        };
        SendMessage(Handle, 0x00B3 /* EM_SETRECT */, IntPtr.Zero, ref rectangle);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TextRectangle
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr parameter, ref TextRectangle rectangle);
}
