using System.Drawing.Drawing2D;
using DComEasy.Core.Localization;

namespace DComEasy.App;

internal sealed class LanguageSelector : Control
{
    private const int LogicalMenuGap = 6;
    private const int LogicalItemHeight = 32;
    private const int LogicalMenuPadding = 4;
    private readonly IReadOnlyList<SupportedLanguage> _languages;
    private readonly ContextMenuStrip _menu;
    private bool _hovered;
    private bool _menuOpen;
    private bool _menuNeedsRebuild;
    private bool _suppressNextClick;
    private SupportedLanguage _selectedLanguage;

    internal event Action<SupportedLanguage>? LanguageSelected;

    internal SupportedLanguage SelectedLanguage => _selectedLanguage;

    internal LanguageSelector(IReadOnlyList<SupportedLanguage> languages, string selectedCode)
    {
        ArgumentNullException.ThrowIfNull(languages);
        if (languages.Count == 0) throw new ArgumentException("At least one language is required.", nameof(languages));

        _languages = languages;
        _selectedLanguage = languages.FirstOrDefault(language =>
            language.Code.Equals(selectedCode, StringComparison.OrdinalIgnoreCase)) ?? languages[0];
        _menu = new ContextMenuStrip
        {
            AutoSize = false,
            BackColor = UiTheme.SurfaceRaised,
            ForeColor = UiTheme.Text,
            Font = UiTheme.BodyFont(),
            DropShadowEnabled = true,
            ShowCheckMargin = true,
            ShowImageMargin = false,
            Renderer = new LanguageMenuRenderer(),
            Padding = new Padding(Scale(LogicalMenuPadding))
        };
        _menu.Closed += (_, e) =>
        {
            _menuOpen = false;
            _hovered = RectangleToScreen(ClientRectangle).Contains(Cursor.Position);
            _suppressNextClick = e.CloseReason == ToolStripDropDownCloseReason.AppClicked
                && RectangleToScreen(ClientRectangle).Contains(Cursor.Position);
            Invalidate();
        };

        SetStyle(ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw |
                 ControlStyles.Selectable |
                 ControlStyles.UserPaint, true);
        BackColor = UiTheme.Sidebar;
        ForeColor = UiTheme.Text;
        Font = UiTheme.BodyFont();
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.ComboBox;
        Text = _selectedLanguage.NativeName;
        RebuildMenu();
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        ToggleMenu();
    }

    protected override void OnDoubleClick(EventArgs e)
    {
        base.OnDoubleClick(e);
        ToggleMenu();
    }

    private void ToggleMenu()
    {
        Focus();
        if (_suppressNextClick)
        {
            _suppressNextClick = false;
            return;
        }
        if (_menu.Visible) _menu.Close();
        else ShowMenu();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space || e.Alt && e.KeyCode == Keys.Down)
        {
            ShowMenu();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Escape && _menuOpen)
        {
            _menu.Close();
            e.Handled = true;
        }
        base.OnKeyDown(e);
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
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_menu.Visible) _menuNeedsRebuild = true;
        else RebuildMenu();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent?.BackColor ?? UiTheme.Sidebar);
        using var shape = ThemedButton.CreateRoundedPath(
            new RectangleF(.5F, .5F, Math.Max(0, Width - 1F), Math.Max(0, Height - 1F)), Scale(7));
        var keyboardFocus = Focused && ShowFocusCues;
        if (_hovered || _menuOpen || keyboardFocus)
        {
            using var fill = new SolidBrush(UiTheme.SurfaceRaised);
            e.Graphics.FillPath(fill, shape);
        }
        if (keyboardFocus)
        {
            using var outline = new Pen(UiTheme.BorderStrong);
            e.Graphics.DrawPath(outline, shape);
        }

        DrawGlobe(e.Graphics);
        TextRenderer.DrawText(e.Graphics, Text, Font,
            new Rectangle(Scale(36), 0, Math.Max(0, Width - Scale(68)), Height),
            Enabled ? UiTheme.Text : UiTheme.DisabledButtonText,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        DrawChevron(e.Graphics);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _menu.Dispose();
        base.Dispose(disposing);
    }

    private void ShowMenu()
    {
        if (_menu.Visible || Width <= 0) return;
        if (_menuNeedsRebuild) RebuildMenu();
        _menuOpen = true;
        Invalidate();

        // Show directly at the final above-left anchor. Unlike the native ComboBox
        // list there is no initial downward popup that must be moved a frame later.
        _menu.Show(this, new Point(Width, -Scale(LogicalMenuGap)), ToolStripDropDownDirection.AboveLeft);
    }

    private void RebuildMenu()
    {
        _menu.SuspendLayout();
        try
        {
            _menu.Items.Clear();
            foreach (var language in _languages.Where(language => language != _selectedLanguage)
                         .Append(_selectedLanguage))
            {
                var item = new ToolStripMenuItem(language.NativeName)
                {
                    AutoSize = false,
                    Checked = language == _selectedLanguage,
                    CheckOnClick = false,
                    ForeColor = UiTheme.Text,
                    BackColor = UiTheme.SurfaceRaised,
                    Font = Font,
                    Tag = language,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Size = new Size(Math.Max(1, Width - Scale(LogicalMenuPadding * 2)), Scale(LogicalItemHeight))
                };
                item.Click += (_, _) => SelectLanguage((SupportedLanguage)item.Tag!);
                _menu.Items.Add(item);
            }

            _menu.Padding = new Padding(Scale(LogicalMenuPadding));
            _menu.Size = new Size(Math.Max(1, Width),
                Scale(LogicalItemHeight) * _menu.Items.Count + Scale(LogicalMenuPadding * 2));
            ApplyRoundedMenuRegion();
            _menuNeedsRebuild = false;
        }
        finally { _menu.ResumeLayout(true); }
    }

    private void SelectLanguage(SupportedLanguage language)
    {
        if (language == _selectedLanguage) return;
        _selectedLanguage = language;
        Text = language.NativeName;
        _menuNeedsRebuild = true;
        Invalidate();
        LanguageSelected?.Invoke(language);
    }

    private void ApplyRoundedMenuRegion()
    {
        if (_menu.Width <= 1 || _menu.Height <= 1) return;
        using var path = ThemedButton.CreateRoundedPath(
            new RectangleF(0, 0, _menu.Width, _menu.Height), Scale(8));
        var previous = _menu.Region;
        _menu.Region = new Region(path);
        previous?.Dispose();
    }

    private void DrawGlobe(Graphics graphics)
    {
        using var pen = new Pen(UiTheme.MutedText, 1.2F * DeviceDpi / 96F);
        var size = Scale(16);
        var x = Scale(11);
        var y = (Height - size) / 2F;
        graphics.DrawEllipse(pen, x, y, size, size);
        graphics.DrawEllipse(pen, x + size * .28F, y, size * .44F, size);
        graphics.DrawLine(pen, x, y + size / 2F, x + size, y + size / 2F);
    }

    private void DrawChevron(Graphics graphics)
    {
        var scale = DeviceDpi / 96F;
        var centerX = Width - Scale(14);
        var centerY = Height / 2F;
        using var pen = new Pen(_hovered || _menuOpen ? UiTheme.Text : UiTheme.MutedText, 1.5F * scale)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        graphics.DrawLines(pen, _menuOpen
            ? [new PointF(centerX - Scale(4), centerY + Scale(2)), new PointF(centerX, centerY - Scale(2)), new PointF(centerX + Scale(4), centerY + Scale(2))]
            : [new PointF(centerX - Scale(2), centerY - Scale(4)), new PointF(centerX + Scale(2), centerY), new PointF(centerX - Scale(2), centerY + Scale(4))]);
    }

    private int Scale(int value) => (int)Math.Round(value * DeviceDpi / 96d);

    private sealed class LanguageMenuRenderer : ToolStripProfessionalRenderer
    {
        internal LanguageMenuRenderer() : base(new LanguageMenuColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected)
            {
                base.OnRenderMenuItemBackground(e);
                return;
            }
            using var path = ThemedButton.CreateRoundedPath(
                new RectangleF(2, 1, Math.Max(0, e.Item.Width - 4), Math.Max(0, e.Item.Height - 2)), 5);
            using var brush = new SolidBrush(UiTheme.Selection);
            e.Graphics.FillPath(brush, path);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var scale = (e.ToolStrip?.DeviceDpi ?? 96) / 96F;
            var centerX = e.ImageRectangle.Left + e.ImageRectangle.Width / 2F;
            var centerY = e.ImageRectangle.Top + e.ImageRectangle.Height / 2F;
            using var pen = new Pen(UiTheme.Text, 1.7F * scale)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            e.Graphics.DrawLines(pen,
            [
                new PointF(centerX - 5F * scale, centerY),
                new PointF(centerX - 1F * scale, centerY + 4F * scale),
                new PointF(centerX + 6F * scale, centerY - 4F * scale)
            ]);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var path = ThemedButton.CreateRoundedPath(
                new RectangleF(.5F, .5F, Math.Max(0, e.ToolStrip.Width - 1F), Math.Max(0, e.ToolStrip.Height - 1F)), 8);
            using var pen = new Pen(UiTheme.Border);
            e.Graphics.DrawPath(pen, path);
        }
    }

    private sealed class LanguageMenuColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => UiTheme.SurfaceRaised;
        public override Color MenuBorder => UiTheme.Border;
        public override Color MenuItemBorder => UiTheme.Selection;
        public override Color MenuItemSelected => UiTheme.Selection;
        public override Color ImageMarginGradientBegin => UiTheme.SurfaceRaised;
        public override Color ImageMarginGradientMiddle => UiTheme.SurfaceRaised;
        public override Color ImageMarginGradientEnd => UiTheme.SurfaceRaised;
        public override Color CheckBackground => UiTheme.SurfaceRaised;
        public override Color CheckSelectedBackground => UiTheme.Selection;
        public override Color CheckPressedBackground => UiTheme.Selection;
    }
}
