namespace DComEasy.App;

internal sealed class ThemedComboBox : ComboBox
{
    private const int WmEraseBackground = 0x0014;
    private const int WmPaint = 0x000F;
    private const int WmPrintClient = 0x0318;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int ContentInset { get; init; } = 8;
    private const int ArrowWidth = 24;
    private PopupBorderWindow? _popupBorderWindow;
    private bool _hovered;
    private bool _dropDownOpen;

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool PaintsIntegratedSurface => true;

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color PopupOutlineColor => UiTheme.Border;

    internal ThemedComboBox()
    {
        BackColor = UiTheme.Input;
        DrawMode = DrawMode.OwnerDrawFixed;
        DropDownStyle = ComboBoxStyle.DropDownList;
        FlatStyle = FlatStyle.Flat;
        Font = UiTheme.BodyFont();
        ForeColor = UiTheme.Text;
        ItemHeight = 24;
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == WmEraseBackground)
        {
            message.Result = new IntPtr(1);
            return;
        }

        if (message.Msg == WmPaint && IsHandleCreated)
        {
            PaintWindow();
            message.Result = IntPtr.Zero;
            return;
        }

        if (message.Msg == WmPrintClient && message.WParam != IntPtr.Zero)
        {
            using var graphics = Graphics.FromHdc(message.WParam);
            PaintBuffered(graphics);
            message.Result = IntPtr.Zero;
            return;
        }

        base.WndProc(ref message);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;

        var selected = (e.State & DrawItemState.Selected) != 0;
        using var background = new SolidBrush(selected ? UiTheme.Selection : UiTheme.Input);
        e.Graphics.FillRectangle(background, e.Bounds);
        var textBounds = Rectangle.Inflate(e.Bounds, -ContentInset, 0);
        if ((e.State & DrawItemState.ComboBoxEdit) == 0 && IsHandleCreated)
        {
            var info = new ComboBoxInfo
            {
                Size = System.Runtime.InteropServices.Marshal.SizeOf<ComboBoxInfo>()
            };
            var popupOrigin = Point.Empty;
            if (GetComboBoxInfo(Handle, ref info) && info.ListHandle != IntPtr.Zero
                && ClientToScreen(info.ListHandle, ref popupOrigin))
            {
                // Both text positions are measured in screen coordinates; this
                // includes the shell inset and the native list's non-client border.
                var textLeft = PointToScreen(new Point(ContentInset, 0)).X - popupOrigin.X;
                textBounds = new Rectangle(textLeft, e.Bounds.Top,
                    Math.Max(0, e.Bounds.Right - ContentInset - textLeft), e.Bounds.Height);
            }
        }
        TextRenderer.DrawText(
            e.Graphics,
            GetItemText(Items[e.Index]),
            Font,
            textBounds,
            Enabled ? UiTheme.Text : UiTheme.DisabledButtonText,
            TextFormatFlags.Left |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding);
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        Invalidate();
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        SyncDropDownWidth();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        SyncDropDownWidth();
    }

    protected override void OnDropDown(EventArgs e)
    {
        _dropDownOpen = true;
        Invalidate();
        SyncDropDownWidth();
        AttachPopupBorder();
        base.OnDropDown(e);
    }

    protected override void OnDropDownClosed(EventArgs e)
    {
        _dropDownOpen = false;
        Invalidate();
        _popupBorderWindow?.ReleaseHandle();
        base.OnDropDownClosed(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _popupBorderWindow?.ReleaseHandle();
            _popupBorderWindow = null;
        }
        base.Dispose(disposing);
    }

    private void PaintIntegratedSurface(Graphics graphics)
    {
        graphics.Clear(UiTheme.Input);
        var textBounds = new Rectangle(
            ContentInset,
            0,
            Math.Max(0, ClientSize.Width - ArrowWidth - ContentInset * 2),
            ClientSize.Height);
        TextRenderer.DrawText(
            graphics,
            SelectedIndex < 0 ? string.Empty : GetItemText(SelectedItem),
            Font,
            textBounds,
            Enabled ? UiTheme.Text : UiTheme.DisabledButtonText,
            TextFormatFlags.Left |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding);

        var arrowColor = !Enabled
            ? UiTheme.FaintText
            : _hovered || _dropDownOpen
                ? UiTheme.Text
                : UiTheme.MutedText;
        AppIcons.Draw(graphics, _dropDownOpen ? AppIcon.ChevronUp : AppIcon.ChevronDown,
            new Rectangle(Math.Max(0, ClientSize.Width - ArrowWidth), 0, ArrowWidth, ClientSize.Height),
            arrowColor, (int)Math.Round(10F * DeviceDpi / 96F));
    }

    private void PaintWindow()
    {
        var deviceContext = BeginPaint(Handle, out var paint);
        try
        {
            if (deviceContext == IntPtr.Zero) return;
            using var graphics = Graphics.FromHdc(deviceContext);
            PaintBuffered(graphics);
        }
        finally
        {
            EndPaint(Handle, ref paint);
        }
    }

    private void PaintBuffered(Graphics target)
    {
        using var buffer = BufferedGraphicsManager.Current.Allocate(target, ClientRectangle);
        PaintIntegratedSurface(buffer.Graphics);
        buffer.Render(target);
    }

    private void SyncDropDownWidth()
    {
        var targetWidth = Parent?.ClientSize.Width ?? Width;
        if (targetWidth > 0 && DropDownWidth != targetWidth)
        {
            DropDownWidth = targetWidth;
        }
    }

    private void AttachPopupBorder()
    {
        var info = new ComboBoxInfo
        {
            Size = System.Runtime.InteropServices.Marshal.SizeOf<ComboBoxInfo>()
        };
        if (!GetComboBoxInfo(Handle, ref info) || info.ListHandle == IntPtr.Zero) return;

        // Attach before Windows positions and shows the list. Moving it later via
        // BeginInvoke exposes the native inset position for one visible frame.
        _popupBorderWindow ??= new PopupBorderWindow(this, PopupOutlineColor);
        _popupBorderWindow.Attach(info.ListHandle);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr BeginPaint(IntPtr windowHandle, out PaintStruct paint);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool EndPaint(IntPtr windowHandle, ref PaintStruct paint);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool GetComboBoxInfo(IntPtr comboBoxHandle, ref ComboBoxInfo comboBoxInfo);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool ClientToScreen(IntPtr windowHandle, ref Point point);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct ComboBoxInfo
    {
        internal int Size;
        internal NativeRectangle ItemRectangle;
        internal NativeRectangle ButtonRectangle;
        internal int ButtonState;
        internal IntPtr ComboBoxHandle;
        internal IntPtr EditHandle;
        internal IntPtr ListHandle;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct PaintStruct
    {
        internal IntPtr DeviceContext;
        internal int Erase;
        internal NativeRectangle PaintRectangle;
        internal int Restore;
        internal int IncrementalUpdate;

        [System.Runtime.InteropServices.MarshalAs(
            System.Runtime.InteropServices.UnmanagedType.ByValArray,
            SizeConst = 32)]
        internal byte[] Reserved;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct NativeRectangle
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }

    private sealed class PopupBorderWindow(ThemedComboBox owner, Color outlineColor) : NativeWindow
    {
        private const int WmWindowPosChanging = 0x0046;
        private const int WmNcPaint = 0x0085;
        private const int WmPaint = 0x000F;

        internal void Attach(IntPtr handle)
        {
            if (Handle == handle) return;
            if (Handle != IntPtr.Zero) ReleaseHandle();
            AssignHandle(handle);
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == WmWindowPosChanging && message.LParam != IntPtr.Zero
                && owner.Parent is { } shell)
            {
                var position = System.Runtime.InteropServices.Marshal.PtrToStructure<WindowPosition>(message.LParam);
                // Keep Windows' vertical placement (including opening upward).
                // Correct horizontal geometry before the first visible paint.
                if ((position.Flags & 0x0002) == 0)
                {
                    position.X = shell.PointToScreen(Point.Empty).X;
                }
                if ((position.Flags & 0x0001) == 0)
                    position.Width = shell.ClientSize.Width;
                System.Runtime.InteropServices.Marshal.StructureToPtr(position, message.LParam, false);
            }
            base.WndProc(ref message);
            if (message.Msg is WmNcPaint or WmPaint) DrawOutline();
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct WindowPosition
        {
            internal IntPtr Window;
            internal IntPtr InsertAfter;
            internal int X;
            internal int Y;
            internal int Width;
            internal int Height;
            internal uint Flags;
        }

        private void DrawOutline()
        {
            if (Handle == IntPtr.Zero || !GetWindowRect(Handle, out var bounds)) return;
            var deviceContext = GetWindowDC(Handle);
            if (deviceContext == IntPtr.Zero) return;
            try
            {
                using var graphics = Graphics.FromHdc(deviceContext);
                using var pen = new Pen(outlineColor);
                graphics.DrawRectangle(
                    pen,
                    0,
                    0,
                    Math.Max(0, bounds.Right - bounds.Left - 1),
                    Math.Max(0, bounds.Bottom - bounds.Top - 1));
            }
            finally
            {
                ReleaseDC(Handle, deviceContext);
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetWindowDC(IntPtr windowHandle);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr windowHandle, IntPtr deviceContext);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr windowHandle, out NativeRectangle rectangle);
    }
}
