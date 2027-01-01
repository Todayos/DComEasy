using System.Runtime.InteropServices;

namespace DComEasy.App;

public partial class MainForm
{
    private const int WmGetMinMaxInfo = 0x0024;
    private const int WmNcHitTest = 0x0084;
    private const uint MonitorDefaultToNearest = 0x00000002;
    private const int HtClient = 1;
    private const int HtCaption = 2;
    private const int HtLeft = 10;
    private const int HtRight = 11;
    private const int HtTop = 12;
    private const int HtTopLeft = 13;
    private const int HtTopRight = 14;
    private const int HtBottom = 15;
    private const int HtBottomLeft = 16;
    private const int HtBottomRight = 17;

    private Control? _windowChrome;
    private readonly List<CaptionHitTestWindow> _captionWindows = [];

    private void InstallDesignWindowChrome(Panel shellHost)
    {
        _windowChrome = new WindowChromeBar(
            () => WindowState = FormWindowState.Minimized,
            () => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized,
            Close)
        {
            Name = "WindowChrome",
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            BackColor = UiTheme.Window,
            Height = 30,
            Width = 138
        };
        _windowChrome.Margin = Padding.Empty;
        Controls.Add(_windowChrome);
        var borders = new[] { "Top", "Right", "Bottom", "Left" }.Select(edge => new WindowBorderLine
        {
            Name = "WindowBorder" + edge, BackColor = UiTheme.WindowBorder,
            Margin = Padding.Empty, TabStop = false
        }).ToArray();
        Controls.AddRange(borders);
        void PositionChrome()
        {
            if (_windowChrome is null) return;
            var inset = Math.Max(1, (int)Math.Round(DeviceDpi / 96F));
            var width = ClientSize.Width;
            var height = ClientSize.Height;
            _windowChrome.Location = new Point(
                Math.Max(inset, width - _windowChrome.Width - inset), inset);
            _windowChrome.BringToFront();
            borders[0].SetBounds(0, 0, width, inset);
            borders[1].SetBounds(width - inset, 0, inset, height);
            borders[2].SetBounds(0, height - inset, width, inset);
            borders[3].SetBounds(0, 0, inset, height);
            foreach (var border in borders) border.BringToFront();
        }
        SizeChanged += (_, _) => PositionChrome();
        PositionChrome();
        Shown += (_, _) => _windowChrome?.BringToFront();
        InstallCaptionHitTesting(shellHost);
    }

    private sealed class WindowBorderLine : Panel
    {
        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg == WmNcHitTest) message.Result = (IntPtr)(-1);
        }
    }

    private void InstallCaptionHitTesting(Control control)
    {
        // Only passive containers and labels forward caption hits. Editors,
        // buttons, grids and their child windows retain their normal behavior.
        if (control is not (Panel or Label or TabControl or SplitContainer) || control is LinkLabel) return;
        _captionWindows.Add(new CaptionHitTestWindow(this, control));
        control.ControlAdded += (_, e) =>
        {
            if (e.Control is not null) InstallCaptionHitTesting(e.Control);
        };
        foreach (Control child in control.Controls) InstallCaptionHitTesting(child);
    }

    private bool IsCaptionPoint(Point point) => ClientRectangle.Contains(point)
        && point.Y < 48 * DeviceDpi / 96
        && (_windowChrome is null || !_windowChrome.Bounds.Contains(point));

    private sealed class CaptionHitTestWindow : NativeWindow
    {
        private readonly MainForm _form;

        internal CaptionHitTestWindow(MainForm form, Control control)
        {
            _form = form;
            control.HandleCreated += (_, _) => AssignHandle(control.Handle);
            control.HandleDestroyed += (_, _) => ReleaseHandle();
            if (control.IsHandleCreated) AssignHandle(control.Handle);
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg != WmNcHitTest) return;
            var screenPoint = new Point((short)(long)message.LParam, (short)((long)message.LParam >> 16));
            if (_form.IsCaptionPoint(_form.PointToClient(screenPoint)))
                message.Result = (IntPtr)(-1); // HTTRANSPARENT: let the owning form handle the caption.
        }
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == WmGetMinMaxInfo) ConstrainMaximizedBounds(message.LParam);
        base.WndProc(ref message);
        if (message.Msg != WmNcHitTest || (int)message.Result != HtClient) return;

        var point = PointToClient(new Point((short)(long)message.LParam, (short)((long)message.LParam >> 16)));
        var grip = Math.Max(6, 6 * DeviceDpi / 96);
        var left = point.X < grip;
        var right = point.X >= ClientSize.Width - grip;
        var top = point.Y < grip;
        var bottom = point.Y >= ClientSize.Height - grip;
        message.Result = (IntPtr)(top && left ? HtTopLeft
            : top && right ? HtTopRight
            : bottom && left ? HtBottomLeft
            : bottom && right ? HtBottomRight
            : left ? HtLeft
            : right ? HtRight
            : top ? HtTop
            : bottom ? HtBottom
            : IsCaptionPoint(point) ? HtCaption
            : HtClient);
    }

    private void ConstrainMaximizedBounds(IntPtr minMaxInfoPointer)
    {
        if (minMaxInfoPointer == IntPtr.Zero || !IsHandleCreated) return;
        var monitor = MonitorFromWindow(Handle, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero) return;
        var monitorInfo = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref monitorInfo)) return;

        var minMaxInfo = Marshal.PtrToStructure<MinMaxInfo>(minMaxInfoPointer);
        minMaxInfo.MaxPosition.X = monitorInfo.WorkArea.Left - monitorInfo.MonitorArea.Left;
        minMaxInfo.MaxPosition.Y = monitorInfo.WorkArea.Top - monitorInfo.MonitorArea.Top;
        minMaxInfo.MaxSize.X = monitorInfo.WorkArea.Right - monitorInfo.WorkArea.Left;
        minMaxInfo.MaxSize.Y = monitorInfo.WorkArea.Bottom - monitorInfo.WorkArea.Top;
        minMaxInfo.MaxTrackSize = minMaxInfo.MaxSize;
        Marshal.StructureToPtr(minMaxInfo, minMaxInfoPointer, false);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr windowHandle, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo monitorInfo);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        internal int X;
        internal int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        internal NativePoint Reserved;
        internal NativePoint MaxSize;
        internal NativePoint MaxPosition;
        internal NativePoint MinTrackSize;
        internal NativePoint MaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        internal int Size;
        internal NativeRect MonitorArea;
        internal NativeRect WorkArea;
        internal uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }
}

internal sealed class WindowChromeBar : Control
{
    private readonly Action _minimize;
    private readonly Action _maximize;
    private readonly Action _close;
    private int _hovered = -1;

    internal WindowChromeBar(Action minimize, Action maximize, Action close)
    {
        _minimize = minimize;
        _maximize = maximize;
        _close = close;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
        AccessibleName = "窗口控制";
        Cursor = Cursors.Default;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var next = Math.Clamp(e.X / Math.Max(1, Width / 3), 0, 2);
        if (_hovered != next) { _hovered = next; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = -1;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
            (_hovered == 0 ? _minimize : _hovered == 1 ? _maximize : _close)();
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(UiTheme.Window);
        var slot = Width / 3F;
        if (_hovered >= 0)
        {
            using var hover = new SolidBrush(_hovered == 2 ? Color.FromArgb(196, 43, 28) : UiTheme.Selection);
            e.Graphics.FillRectangle(hover, _hovered * slot, 0, slot + 1, Height);
        }
        using var normalPen = new Pen(UiTheme.Text, 1F);
        using var closePen = new Pen(_hovered == 2 ? Color.White : UiTheme.Text, 1F);
        var cy = Height / 2F;
        e.Graphics.DrawLine(normalPen, slot / 2F - 5, cy + 3, slot / 2F + 5, cy + 3);
        var mx = slot + slot / 2F;
        e.Graphics.DrawRectangle(normalPen, mx - 4, cy - 4, 8, 8);
        var cx = slot * 2 + slot / 2F;
        e.Graphics.DrawLine(closePen, cx - 4, cy - 4, cx + 4, cy + 4);
        e.Graphics.DrawLine(closePen, cx + 4, cy - 4, cx - 4, cy + 4);
    }
}
