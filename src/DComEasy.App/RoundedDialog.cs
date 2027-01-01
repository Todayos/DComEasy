using System.Runtime.InteropServices;

namespace DComEasy.App;

internal class RoundedDialog : Form
{
    private readonly System.ComponentModel.IContainer _fontComponents = new System.ComponentModel.Container();
    private int OutlineWidth => Math.Max(1, (int)Math.Round(DeviceDpi / 96F));
    private int CornerRadius => (int)Math.Round(12F * DeviceDpi / 96F);
    private bool _nativeCorners;
    private DialogBackdrop? _backdrop;

    internal RoundedDialog()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        // Constructors use 96-DPI logical units; WinForms scales them on first display.
        Padding = new Padding(1);
        ThemedToolTip.AttachAutomatic(this, _fontComponents);
        ThemedEditMenu.AttachTree(this);
    }

    protected static readonly Padding CardInset = new(18, 14, 18, 14);

    protected void SetDialogContent(DialogHeader header, Control content, DialogFooter? actions, bool hasScrollBar = false)
    {
        var background = new Panel { Dock = DockStyle.Fill, BackColor = UiTheme.Window };
        var body = new Panel { Dock = DockStyle.Fill, Padding = CardInset };
        var card = new ThemedPanel
        {
            Dock = DockStyle.Fill, Padding = hasScrollBar ? new Padding(18, 14, 4, 14) : CardInset
        };
        content.Dock = DockStyle.Fill;
        card.Controls.Add(content);
        body.Controls.Add(card);
        background.Controls.Add(body);
        if (actions is not null) background.Controls.Add(actions);
        header.Dock = DockStyle.Top;
        background.Controls.Add(header);
        Controls.Add(background);
    }

    protected override void SetVisibleCore(bool value)
    {
        // Modal and Owner are set by ShowDialog before the first visible frame.
        try
        {
            if (value && Modal && _backdrop is null &&
                Owner is { Visible: true, WindowState: not FormWindowState.Minimized } parent)
            {
                _backdrop = new DialogBackdrop(parent);
                _backdrop.Show(parent);
                _backdrop.Enabled = false;
            }
            base.SetVisibleCore(value);
        }
        finally
        {
            if (!Visible) ReleaseBackdrop();
        }
    }

    private void ReleaseBackdrop()
    {
        _backdrop?.Dispose();
        _backdrop = null;
    }

    private sealed class DialogBackdrop : Form
    {
        private readonly Form _parent;

        internal DialogBackdrop(Form parent)
        {
            _parent = parent;
            Name = "DialogBackdrop";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            BackColor = UiTheme.Text;
            Opacity = 0.28;
            FitToParent();
            parent.LocationChanged += ParentBoundsChanged;
            parent.ClientSizeChanged += ParentBoundsChanged;
        }

        protected override bool ShowWithoutActivation => true;

        private void ParentBoundsChanged(object? sender, EventArgs e) => FitToParent();

        private void FitToParent()
        {
            Bounds = _parent.RectangleToScreen(_parent.ClientRectangle);
            if (_parent is not RoundedDialog dialog) return;
            using var path = ThemedButton.CreateRoundedPath(ClientRectangle, dialog.CornerRadius);
            Region = new Region(path);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _parent.LocationChanged -= ParentBoundsChanged;
                _parent.ClientSizeChanged -= ParentBoundsChanged;
            }
            base.Dispose(disposing);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ReleaseBackdrop();
            _fontComponents.Dispose();
        }
        base.Dispose(disposing);
    }

    internal void DragFromHeader()
    {
        ReleaseCapture();
        SendMessage(Handle, 0x00A1, (IntPtr)2, IntPtr.Zero); // WM_NCLBUTTONDOWN / HTCAPTION
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // A window Region has only on/off pixels, so its curved edge looks
        // stair-stepped even when the outline itself is drawn with antialiasing.
        // Let DWM composite the whole window edge on supported Windows builds.
        var rounded = 2; // DWMWCP_ROUND
        try { _nativeCorners = DwmSetWindowAttribute(Handle, 33, ref rounded, sizeof(int)) == 0; }
        catch (DllNotFoundException) { _nativeCorners = false; }
        catch (EntryPointNotFoundException) { _nativeCorners = false; }
        UpdateCorners();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (IsHandleCreated) UpdateCorners();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        Padding = new Padding(OutlineWidth);
        UpdateCorners();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_nativeCorners) return;
        // Keep docked content inside the curved outline, including the blue header.
        foreach (Control content in Controls)
        {
            if (content.Dock != DockStyle.Fill || content.Width <= 0 || content.Height <= 0) continue;
            using var path = ThemedButton.CreateRoundedPath(
                new RectangleF(0, 0, content.Width, content.Height), Math.Max(1, CornerRadius - OutlineWidth));
            var previous = content.Region;
            content.Region = new Region(path);
            previous?.Dispose();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (ClientSize.Width <= OutlineWidth || ClientSize.Height <= OutlineWidth) return;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var path = ThemedButton.CreateRoundedPath(
            new RectangleF(OutlineWidth / 2F, OutlineWidth / 2F,
                ClientSize.Width - OutlineWidth, ClientSize.Height - OutlineWidth), CornerRadius);
        using var pen = new Pen(UiTheme.Border, OutlineWidth);
        e.Graphics.DrawPath(pen, path);
    }

    private void UpdateCorners()
    {
        if (Width <= 0 || Height <= 0) return;
        if (_nativeCorners)
        {
            var oldRegion = Region;
            Region = null;
            oldRegion?.Dispose();
            foreach (Control content in Controls)
            {
                if (content.Dock != DockStyle.Fill) continue;
                var oldContentRegion = content.Region;
                content.Region = null;
                oldContentRegion?.Dispose();
            }
            return;
        }
        // Clip the complete window, not just the painted header, on older Windows too.
        using var path = ThemedButton.CreateRoundedPath(
            new RectangleF(0, 0, Width, Height), CornerRadius);
        var previous = Region;
        Region = new Region(path);
        previous?.Dispose();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
