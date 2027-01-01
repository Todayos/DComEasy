namespace DComEasy.App;

internal static class UiTheme
{
    internal static Font CreateFont(float size, FontStyle style = FontStyle.Bold, GraphicsUnit unit = GraphicsUnit.Point)
        => BundledFonts.CreateFont(size, style, unit);
    internal const float BodyFontSize = 9.25F;
    // Keep the original font outlines at small sizes. System-default grid
    // fitting makes the same font look cut off in different custom controls.
    internal const System.Drawing.Text.TextRenderingHint TextRendering = System.Drawing.Text.TextRenderingHint.AntiAlias;
    internal const int InputHeight = 32;
    internal const float SectionTitleFontSize = 12.75F;
    internal const float BrandTitleFontSize = 16F;

    internal static Font BodyFont(bool strong = false) => CreateFont(
        BodyFontSize,
        FontStyle.Bold,
        GraphicsUnit.Point);

    internal static Font GridFont(bool strong = false) => CreateFont(
        9.25F,
        FontStyle.Bold,
        GraphicsUnit.Point);

    internal static Font SectionTitleFont() => CreateFont(
        SectionTitleFontSize,
        FontStyle.Bold,
        GraphicsUnit.Point);

    internal static Font BrandTitleFont() => CreateFont(
        BrandTitleFontSize,
        FontStyle.Bold,
        GraphicsUnit.Point);

    // Keep surface text, filled actions, and semantic status colors independent.
    internal static readonly Color Window = Color.FromArgb(239, 245, 255);
    internal static readonly Color WindowBorder = Color.FromArgb(221, 224, 228);
    internal static readonly Color Sidebar = Color.FromArgb(230, 241, 255);
    internal static readonly Color Surface = Color.White;
    internal static readonly Color SurfaceRaised = Color.FromArgb(233, 241, 253);
    internal static readonly Color Input = Color.White;
    internal static readonly Color Border = Color.FromArgb(207, 223, 249);
    internal static readonly Color GridLine = Color.FromArgb(217, 228, 245);
    internal static readonly Color BorderStrong = Color.FromArgb(174, 194, 226);
    internal static readonly Color ButtonBorder = Color.FromArgb(182, 202, 234);
    internal static readonly Color Text = Color.FromArgb(15, 29, 55);
    internal static readonly Color MutedText = Color.FromArgb(61, 82, 118);
    internal static readonly Color FaintText = Color.FromArgb(91, 112, 145);
    internal static readonly Color Accent = Color.FromArgb(12, 102, 245);
    internal static readonly Color NavigationSelected = Color.FromArgb(248, 251, 255);
    internal static readonly Color NavigationText = Accent;
    internal static readonly Color Success = Color.FromArgb(12, 153, 75);
    internal static readonly Color SuccessSurface = Color.FromArgb(230, 248, 238);
    internal static readonly Color RedSurface = Color.FromArgb(253, 236, 236);
    internal static readonly Color AmberSurface = Color.FromArgb(255, 247, 233);
    internal static readonly Color Blue = Accent;
    internal static readonly Color BlueDark = Color.FromArgb(234, 243, 255);
    internal static readonly Color Amber = Color.FromArgb(205, 106, 0);
    internal static readonly Color AmberDark = Color.FromArgb(255, 244, 223);
    internal static readonly Color Red = Color.FromArgb(217, 45, 32);
    internal static readonly Color RedDark = Color.FromArgb(253, 236, 236);
    internal static readonly Color Disabled = Color.FromArgb(229, 235, 244);
    internal static readonly Color Selection = Color.FromArgb(219, 235, 255);
    internal static readonly Color PrimaryButtonText = Color.White;
    internal static readonly Color DisabledButtonText = Color.FromArgb(68, 83, 103);
    internal static readonly Color DestructiveButtonText = Red;
    internal static readonly Color PrimaryHover = Color.FromArgb(15, 104, 232);
    internal static readonly Color PrimaryPressed = Color.FromArgb(9, 88, 217);
    internal static readonly Color SecondaryHover = Color.FromArgb(231, 242, 255);
    internal static readonly Color DestructiveHover = Color.FromArgb(255, 226, 231);

    internal static void StyleGrid(DataGridView grid, bool fullRowSelection)
    {
        // Keep the control font and cell fonts on the same baseline, including
        // editable grids and controls created by DataGridView at runtime.
        grid.Font = GridFont();
        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.BackgroundColor = Surface;
        grid.BorderStyle = BorderStyle.None;
        grid.CellBorderStyle = DataGridViewCellBorderStyle.None;
        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
        grid.EnableHeadersVisualStyles = false;
        grid.GridColor = GridLine;
        grid.RowHeadersVisible = false;
        grid.SelectionMode = fullRowSelection
            ? DataGridViewSelectionMode.FullRowSelect
            : DataGridViewSelectionMode.CellSelect;
        grid.ColumnHeadersHeight = 36;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.RowTemplate.Height = 34;
        grid.RowTemplate.MinimumHeight = 34;
        grid.DefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Surface,
            ForeColor = Text,
            SelectionBackColor = Selection,
            SelectionForeColor = Text,
            Font = GridFont(),
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            Padding = new Padding(8, 2, 8, 2)
        };
        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            BackColor = SurfaceRaised,
            ForeColor = Text,
            SelectionBackColor = SurfaceRaised,
            SelectionForeColor = Text,
            Font = GridFont(strong: true),
            Padding = new Padding(8, 2, 8, 2),
            WrapMode = DataGridViewTriState.True
        };
    }

    internal static void StyleDcomPermissionGrid(DataGridView grid)
    {
        StyleGrid(grid, fullRowSelection: false);
        grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        grid.ColumnHeadersHeight = 36;
        grid.RowTemplate.MinimumHeight = 34;
        grid.RowTemplate.Height = 34;
    }

    internal static void StyleButton(Button button, bool primary = false, bool destructive = false)
    {
        if (button is ThemedButton themedButton)
        {
            themedButton.Kind = primary
                ? ThemedButtonKind.Primary
                : destructive
                    ? ThemedButtonKind.Destructive
                    : ThemedButtonKind.Secondary;
        }
        button.AutoSize = true;
        button.BackColor = primary ? Accent : Surface;
        button.ForeColor = primary ? PrimaryButtonText : destructive ? DestructiveButtonText : Text;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderColor = primary ? Accent : destructive ? RedDark : ButtonBorder;
        button.FlatAppearance.BorderSize = button is ThemedButton ? 0 : 1;
        button.FlatAppearance.MouseOverBackColor = primary ? PrimaryHover : SecondaryHover;
        button.FlatAppearance.MouseDownBackColor = primary ? PrimaryPressed : Selection;
        button.Font = CreateFont(9.5F);
        button.Height = 36;
        button.MinimumSize = new Size(104, 36);
        button.Padding = new Padding(16, 3, 16, 3);
        button.UseVisualStyleBackColor = false;
        button.Cursor = Cursors.Hand;
    }

    internal static void StyleTextBox(TextBoxBase textBox, bool logOutput = false)
    {
        textBox.BackColor = Input;
        textBox.ForeColor = Text;
        textBox.BorderStyle = BorderStyle.None;
        textBox.Font = BodyFont();
    }
}

internal sealed class ThemedPanel : Panel
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Color OutlineColor { get; set; } = UiTheme.Border;

    public ThemedPanel()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = UiTheme.Surface;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? UiTheme.Window);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var path = ThemedButton.CreateRoundedPath(
            new RectangleF(0, 0, Math.Max(0, Width - 1F), Math.Max(0, Height - 1F)), 10 * DeviceDpi / 96);
        using var background = new SolidBrush(BackColor);
        e.Graphics.FillPath(background, path);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var path = ThemedButton.CreateRoundedPath(
            new RectangleF(0, 0, Math.Max(0, Width - 1F), Math.Max(0, Height - 1F)), 10 * DeviceDpi / 96);
        using var pen = new Pen(OutlineColor);
        e.Graphics.DrawPath(pen, path);
        base.OnPaint(e);
    }
}

internal sealed class InputShellPanel : TableLayoutPanel
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal int CornerRadius => 6;

    internal InputShellPanel()
    {
        DoubleBuffered = true;
        BackColor = UiTheme.Input;
    }

    protected override void OnEnter(EventArgs e)
    {
        base.OnEnter(e);
        Invalidate();
    }

    protected override void OnLeave(EventArgs e)
    {
        base.OnLeave(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.Clear(Parent?.BackColor ?? UiTheme.Surface);
        // With the default pixel offset, integer coordinates center a 1px stroke
        // on each edge pixel. Half-pixel coordinates blur the top/left over two
        // pixels while clipping the bottom/right antialiasing outside the shell.
        using var path = ThemedButton.CreateRoundedPath(
            new RectangleF(0, 0, Math.Max(0, Width - 1F), Math.Max(0, Height - 1F)),
            CornerRadius);
        using var background = new SolidBrush(UiTheme.Input);
        using var pen = new Pen(ContainsFocus ? UiTheme.Accent : UiTheme.BorderStrong);
        e.Graphics.FillPath(background, path);
        e.Graphics.DrawPath(pen, path);
    }
}

internal sealed class StepBadge : Control
{
    private readonly int _step;
    private readonly bool _subtle;

    internal StepBadge(int step, bool subtle = false)
    {
        _step = step;
        _subtle = subtle;
        DoubleBuffered = true;
        Font = subtle ? UiTheme.GridFont() : UiTheme.CreateFont(10.5F, FontStyle.Bold);
        ForeColor = subtle ? UiTheme.Accent : Color.White;
        BackColor = UiTheme.Surface;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(_subtle ? UiTheme.SurfaceRaised : UiTheme.Accent);
        e.Graphics.FillEllipse(brush, 1, 1, Width - 2, Height - 2);
        TextRenderer.DrawText(e.Graphics, _step.ToString(), Font, ClientRectangle, ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}

internal static class NativeWindowTheme
{
    private const int UseImmersiveDarkModeBefore20H1 = 19;
    private const int UseImmersiveDarkMode = 20;

    internal static void ApplyTitleBar(Form form)
    {
        form.HandleCreated += (_, _) => TryApply(form.Handle);
        if (form.IsHandleCreated) TryApply(form.Handle);
    }

    internal static void ApplyControls(Control root)
    {
        foreach (Control control in DescendantsAndSelf(root))
        {
            if (control is TextBoxBase or ComboBox or DataGridView)
            {
                control.HandleCreated += (_, _) => TryApplyControlTheme(control.Handle);
                if (control.IsHandleCreated) TryApplyControlTheme(control.Handle);
            }
        }
    }

    private static IEnumerable<Control> DescendantsAndSelf(Control root)
    {
        yield return root;
        foreach (Control child in root.Controls)
        {
            foreach (var descendant in DescendantsAndSelf(child))
            {
                yield return descendant;
            }
        }
    }

    private static void TryApply(IntPtr handle)
    {
        if (!OperatingSystem.IsWindows()) return;

        var enabled = 0;
        try
        {
            var result = DwmSetWindowAttribute(
                handle,
                UseImmersiveDarkMode,
                ref enabled,
                sizeof(int));
            if (result != 0)
            {
                DwmSetWindowAttribute(
                    handle,
                    UseImmersiveDarkModeBefore20H1,
                    ref enabled,
                    sizeof(int));
            }
            // Windows 11 supports caption colors; older Windows ignores these
            // attributes and retains its normal light title bar.
            var caption = ColorTranslator.ToWin32(UiTheme.Window);
            var text = ColorTranslator.ToWin32(UiTheme.Text);
            var border = ColorTranslator.ToWin32(UiTheme.Border);
            DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));
            DwmSetWindowAttribute(handle, 36, ref text, sizeof(int));
            DwmSetWindowAttribute(handle, 34, ref border, sizeof(int));
        }
        catch (DllNotFoundException)
        {
            // Older Windows versions keep their native title bar theme.
        }
        catch (EntryPointNotFoundException)
        {
            // Older Windows versions keep their native title bar theme.
        }
    }

    private static void TryApplyControlTheme(IntPtr handle)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            SetWindowTheme(handle, "Explorer", null);
        }
        catch (DllNotFoundException)
        {
            // Older Windows versions keep their native control theme.
        }
        catch (EntryPointNotFoundException)
        {
            // Older Windows versions keep their native control theme.
        }
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr windowHandle,
        int attribute,
        ref int attributeValue,
        int attributeSize);

    [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SetWindowTheme(
        IntPtr windowHandle,
        string? subApplicationName,
        string? subIdList);
}
