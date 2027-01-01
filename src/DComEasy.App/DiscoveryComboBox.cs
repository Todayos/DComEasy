using DComEasy.Core.Localization;

namespace DComEasy.App;

/// <summary>
/// Editable discovery field with a single, app-owned paint path. A native editable
/// ComboBox paints its own edit window and arrow, which cannot be reliably combined
/// with the application's rounded input shell without duplicate chrome and flicker.
/// </summary>
internal sealed class DiscoveryComboBox : UserControl
{
    private const int SearchButtonWidth = 36;
    private const int DropDownButtonWidth = 28;
    private const int PopupRowHeight = 32;
    private readonly TextBox _editor;
    private readonly DiscoveryIconButton _searchButton;
    private readonly DiscoveryIconButton _dropDownButton;
    private readonly DiscoveryListBox _list;
    private readonly ToolStripControlHost _listHost;
    private readonly ToolStripDropDown _popup;
    private bool _suppressEditorEvents;

    internal event EventHandler? DiscoveryRequested;
    internal event EventHandler? SelectionChangeCommitted;
    internal event EventHandler? TextUpdate;

    internal DiscoveryComboBox()
    {
        BackColor = UiTheme.Input;
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        TabStop = true;

        _editor = new TextBox
        {
            AutoSize = false,
            BackColor = UiTheme.Input,
            BorderStyle = BorderStyle.None,
            ForeColor = UiTheme.Text,
            Font = UiTheme.BodyFont(),
            Margin = Padding.Empty,
            TabIndex = 0
        };
        _searchButton = new DiscoveryIconButton(AppIcon.Search, 14)
        {
            BackColor = UiTheme.Input,
            Cursor = Cursors.Hand,
            Name = "DiscoverySearchButton",
            TabStop = false
        };
        _dropDownButton = new DiscoveryIconButton(AppIcon.ChevronDown, 9, drawLeadingDivider: true)
        {
            BackColor = UiTheme.Input,
            Cursor = Cursors.Hand,
            Name = "DiscoveryDropDownButton",
            TabStop = false
        };
        _list = new DiscoveryListBox
        {
            BackColor = UiTheme.Input,
            BorderStyle = BorderStyle.None,
            DrawMode = DrawMode.OwnerDrawFixed,
            Font = UiTheme.BodyFont(),
            ForeColor = UiTheme.Text,
            IntegralHeight = false,
            ItemHeight = PopupRowHeight,
            Margin = Padding.Empty
        };
        _listHost = new ToolStripControlHost(_list)
        {
            AutoSize = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        _popup = new ToolStripDropDown
        {
            AutoClose = true,
            AutoSize = false,
            BackColor = UiTheme.BorderStrong,
            DropShadowEnabled = true,
            LayoutStyle = ToolStripLayoutStyle.Flow,
            Margin = Padding.Empty,
            Padding = new Padding(1),
            Renderer = new DiscoveryPopupRenderer()
        };
        _popup.Items.Add(_listHost);

        Controls.Add(_editor);
        Controls.Add(_searchButton);
        Controls.Add(_dropDownButton);

        _editor.TextChanged += EditorTextChanged;
        _editor.KeyDown += EditorKeyDown;
        _editor.Enter += (_, _) => Parent?.Invalidate();
        _editor.Leave += (_, _) => Parent?.Invalidate();
        _searchButton.Click += (_, _) => DiscoveryRequested?.Invoke(this, EventArgs.Empty);
        _dropDownButton.Click += (_, _) => ToggleDropDown();
        _list.MouseDown += ListMouseDown;
        _list.KeyDown += ListKeyDown;
        _popup.Opened += (_, _) => _dropDownButton.Active = true;
        _popup.Closed += (_, _) =>
        {
            _dropDownButton.Active = false;
            Parent?.Invalidate();
        };
    }

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal ListBox.ObjectCollection Items => _list.Items;

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal object? SelectedItem => _list.SelectedItem;

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int SelectedIndex
    {
        get => _list.SelectedIndex;
        set => _list.SelectedIndex = value;
    }

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool DroppedDown
    {
        get => _popup.Visible;
        set
        {
            if (value) OpenDropDown();
            else _popup.Close(ToolStripDropDownCloseReason.CloseCalled);
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int MaxDropDownItems { get; set; } = 12;

    internal TextBox Editor => _editor;

    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text
    {
        get => _editor?.Text ?? base.Text;
        set
        {
            value ??= string.Empty;
            if (_editor is null)
            {
                base.Text = value;
                return;
            }
            if (_editor.Text == value) return;
            _suppressEditorEvents = true;
            try
            {
                _editor.Text = value;
                base.Text = value;
            }
            finally { _suppressEditorEvents = false; }
        }
    }

    internal void BeginUpdate() => _list.BeginUpdate();

    internal void EndUpdate() => _list.EndUpdate();

    internal bool FocusEditor() => _editor.Focus();

    internal void AttachToolTips(ThemedToolTip toolTip)
    {
        UiBindings.BindAction(_searchButton, "DiscoverySearchToolTip", () =>
        {
            var text = UiText.Get("App.Discovery.Action");
            _searchButton.AccessibleName = text;
            toolTip.SetToolTip(_searchButton, text);
        });
        UiBindings.BindAction(_dropDownButton, "DiscoveryListToolTip", () =>
        {
            var text = UiText.Get("App.Discovery.SelectAction");
            _dropDownButton.AccessibleName = text;
            toolTip.SetToolTip(_dropDownButton, text);
        });
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var editorHeight = Math.Min(22, ClientSize.Height);
        var actionWidth = Math.Min(ClientSize.Width, SearchButtonWidth + DropDownButtonWidth);
        var dropDownWidth = Math.Min(DropDownButtonWidth, actionWidth);
        var searchWidth = Math.Max(0, actionWidth - dropDownWidth);
        _editor.SetBounds(0, Math.Max(0, (ClientSize.Height - editorHeight) / 2),
            Math.Max(0, ClientSize.Width - actionWidth), editorHeight);
        _searchButton.SetBounds(Math.Max(0, ClientSize.Width - actionWidth), 0,
            searchWidth, ClientSize.Height);
        _dropDownButton.SetBounds(Math.Max(0, ClientSize.Width - dropDownWidth), 0,
            dropDownWidth, ClientSize.Height);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateRoundedClip();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateRoundedClip();
    }

    protected override void OnEnter(EventArgs e)
    {
        base.OnEnter(e);
        _editor.Focus();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        _editor.Enabled = Enabled;
        _searchButton.Enabled = Enabled;
        _dropDownButton.Enabled = Enabled;
        if (!Enabled) DroppedDown = false;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _popup.Dispose();
        base.Dispose(disposing);
    }

    private void EditorTextChanged(object? sender, EventArgs e)
    {
        if (_suppressEditorEvents) return;
        base.Text = _editor.Text;
        _list.SelectedIndex = -1;
        TextUpdate?.Invoke(this, EventArgs.Empty);
    }

    private void EditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.F4 || e.Alt && e.KeyCode == Keys.Down)
        {
            ToggleDropDown();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Escape && DroppedDown)
        {
            DroppedDown = false;
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    private void ToggleDropDown()
    {
        if (DroppedDown) DroppedDown = false;
        else OpenDropDown();
    }

    private void OpenDropDown()
    {
        if (!Enabled || DroppedDown) return;
        if (_list.Items.Count == 0) return;

        var anchor = Parent ?? this;
        var width = Math.Max(1, anchor.ClientSize.Width);
        var rows = Math.Max(1, Math.Min(MaxDropDownItems, _list.Items.Count));
        var height = rows * PopupRowHeight + _popup.Padding.Vertical;
        _listHost.Size = new Size(width - _popup.Padding.Horizontal, height - _popup.Padding.Vertical);
        _list.Size = _listHost.Size;
        _popup.Size = new Size(width, height);

        var screenPoint = anchor.PointToScreen(new Point(0, anchor.ClientSize.Height + 3));
        var workingArea = Screen.FromControl(anchor).WorkingArea;
        if (screenPoint.Y + height > workingArea.Bottom)
            screenPoint.Y = anchor.PointToScreen(Point.Empty).Y - height - 3;
        _popup.Show(screenPoint);
        _list.Focus();
    }

    private void UpdateRoundedClip()
    {
        if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
        var radius = Math.Max(1, (int)Math.Round(5F * DeviceDpi / 96F));
        using var path = ThemedButton.CreateRoundedPath(
            new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), radius);
        var previous = Region;
        Region = new Region(path);
        previous?.Dispose();
    }

    private void ListMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        var index = _list.IndexFromPoint(e.Location);
        if (index < 0) return;
        _list.SelectedIndex = index;
        CommitSelection();
    }

    private void ListKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter && _list.SelectedIndex >= 0)
        {
            CommitSelection();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
        else if (e.KeyCode == Keys.Escape)
        {
            DroppedDown = false;
            _editor.Focus();
            e.Handled = true;
            e.SuppressKeyPress = true;
        }
    }

    private void CommitSelection()
    {
        if (_list.SelectedItem is null) return;
        Text = _list.GetItemText(_list.SelectedItem) ?? string.Empty;
        DroppedDown = false;
        _editor.Focus();
        SelectionChangeCommitted?.Invoke(this, EventArgs.Empty);
    }

    private sealed class DiscoveryIconButton : Control
    {
        private const int DividerHeight = 14;
        private readonly AppIcon _icon;
        private readonly int _iconSize;
        private readonly bool _drawLeadingDivider;
        private bool _hovered;
        private bool _pressed;
        private bool _active;

        [System.ComponentModel.DesignerSerializationVisibility(
            System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool Active
        {
            get => _active;
            set
            {
                if (_active == value) return;
                _active = value;
                Invalidate();
            }
        }

        [System.ComponentModel.DesignerSerializationVisibility(
            System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal bool DrawsLeadingDivider => _drawLeadingDivider;

        internal DiscoveryIconButton(AppIcon icon, int iconSize, bool drawLeadingDivider = false)
        {
            _icon = icon;
            _iconSize = iconSize;
            _drawLeadingDivider = drawLeadingDivider;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw |
                     ControlStyles.UserPaint, true);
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
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.Clear(!Enabled
                ? UiTheme.Disabled
                : _pressed || _active
                    ? UiTheme.Selection
                    : _hovered ? UiTheme.SecondaryHover : UiTheme.Input);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var color = Enabled
                ? _hovered || _active ? UiTheme.Text : UiTheme.MutedText
                : UiTheme.FaintText;
            if (_drawLeadingDivider)
            {
                var dividerHeight = Math.Min(ClientSize.Height,
                    (int)Math.Round(DividerHeight * DeviceDpi / 96F));
                var dividerTop = (ClientSize.Height - dividerHeight) / 2;
                using var divider = new Pen(UiTheme.Border);
                e.Graphics.DrawLine(divider, 0, dividerTop, 0,
                    Math.Max(dividerTop, dividerTop + dividerHeight - 1));
            }
            AppIcons.Draw(e.Graphics, _active && _icon == AppIcon.ChevronDown ? AppIcon.ChevronUp : _icon,
                ClientRectangle, color, (int)Math.Round(_iconSize * DeviceDpi / 96F));
        }
    }

    private sealed class DiscoveryListBox : ListBox
    {
        private int _hotIndex = -1;

        internal DiscoveryListBox()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var hotIndex = IndexFromPoint(e.Location);
            if (_hotIndex == hotIndex) return;
            _hotIndex = hotIndex;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hotIndex < 0) return;
            _hotIndex = -1;
            Invalidate();
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var selected = (e.State & DrawItemState.Selected) != 0;
            var hot = e.Index == _hotIndex;
            using var background = new SolidBrush(selected
                ? UiTheme.Selection
                : hot ? UiTheme.SecondaryHover : UiTheme.Input);
            e.Graphics.FillRectangle(background, e.Bounds);
            if (selected)
            {
                using var accent = new SolidBrush(UiTheme.Accent);
                e.Graphics.FillRectangle(accent, e.Bounds.Left, e.Bounds.Top, 3, e.Bounds.Height);
            }
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font,
                new Rectangle(e.Bounds.Left + 12, e.Bounds.Top,
                    Math.Max(0, e.Bounds.Width - 20), e.Bounds.Height),
                UiTheme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            if (e.Index < Items.Count - 1)
            {
                using var separator = new Pen(UiTheme.GridLine);
                e.Graphics.DrawLine(separator, e.Bounds.Left + 12, e.Bounds.Bottom - 1,
                    e.Bounds.Right - 8, e.Bounds.Bottom - 1);
            }
        }
    }

    private sealed class DiscoveryPopupRenderer : ToolStripRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            => e.Graphics.Clear(UiTheme.BorderStrong);

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            // The one-pixel popup padding is the border; suppress the platform's
            // additional 3D outline so the list has only one visible edge.
        }
    }
}
