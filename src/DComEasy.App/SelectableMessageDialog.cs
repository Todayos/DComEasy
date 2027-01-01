using DComEasy.Core.Localization;
namespace DComEasy.App;

internal readonly record struct DialogTextEmphasis(string Text, Color Color, bool Enlarge = true);

internal sealed class SelectableMessageDialog : RoundedDialog
{
    private readonly RichTextBox _messageBox;
    private readonly SlimRichTextBoxScrollBar? _messageScrollBar;
    private readonly DialogFooter? _footer;

    private SelectableMessageDialog(
        string text,
        string caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        bool showScrollbar,
        IReadOnlyList<DialogTextEmphasis>? emphasis,
        int minimumHeight)
        : this(text, caption, buttons, icon, defaultButton, showScrollbar, emphasis, minimumHeight,
            showButtons: true, useSlimScrollBar: false, detectLinks: false)
    {
    }

    private SelectableMessageDialog(
        string text,
        string caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton,
        bool showScrollbar,
        IReadOnlyList<DialogTextEmphasis>? emphasis,
        int minimumHeight,
        bool showButtons,
        bool useSlimScrollBar,
        bool detectLinks)
    {
        Text = caption;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        Font = UiTheme.BodyFont();
        var width = text.Length > 300 || useSlimScrollBar ? 680 : 560;
        var bodyFont = UiTheme.CreateFont(10F, FontStyle.Regular);
        var height = CalculateHeight(text, bodyFont, width, showButtons, minimumHeight);
        ClientSize = new Size(width + Padding.Horizontal, height + Padding.Vertical);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowIcon = false;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        NativeWindowTheme.ApplyTitleBar(this);

        _messageBox = UiBindings.Bind(UiBindings.Bind(new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            DetectUrls = detectLinks,
            BackColor = UiTheme.Surface,
            ForeColor = UiTheme.Text,
            BorderStyle = BorderStyle.None,
            Font = bodyFont,
            Text = text,
            WordWrap = true,
            ScrollBars = RichTextBoxScrollBars.None,
            ShortcutsEnabled = true,
            Margin = Padding.Empty,
            AccessibleName = UiText.Get("App.SelectableMessageDialog.MessageContent"),
            AccessibleDescription = UiText.Get("App.SelectableMessageDialog.SelectMessageTextAndPressCtrlC")
        }, "AccessibleName", () => UiText.Get("App.SelectableMessageDialog.MessageContent")), "AccessibleDescription", () => UiText.Get("App.SelectableMessageDialog.SelectMessageTextAndPressCtrlC"));

        if (emphasis is null) FormatMessage(icon);
        else
        {
            using var emphasisFont = UiTheme.CreateFont(
                bodyFont.Size + 3F, FontStyle.Bold, GraphicsUnit.Point);
            if (detectLinks)
            {
                using var labelFont = UiTheme.CreateFont(bodyFont.Size, FontStyle.Bold);
                foreach (var line in _messageBox.Lines)
                {
                    var separator = line.IndexOf(": ", StringComparison.Ordinal);
                    if (separator <= 0) continue;
                    _messageBox.Select(_messageBox.Text.IndexOf(line, StringComparison.Ordinal), separator + 1);
                    _messageBox.SelectionFont = labelFont;
                    _messageBox.SelectionColor = UiTheme.MutedText;
                }
            }
            foreach (var item in emphasis)
            {
                var start = _messageBox.Text.IndexOf(item.Text, StringComparison.Ordinal);
                if (start < 0 || item.Text.Length == 0) continue;
                _messageBox.Select(start, item.Text.Length);
                if (item.Enlarge) _messageBox.SelectionFont = emphasisFont;
                _messageBox.SelectionColor = item.Color;
            }
            _messageBox.Select(0, 0);
        }

        CopyableMessage.Attach(_messageBox);
        if (detectLinks)
        {
            _messageBox.LinkClicked += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.LinkText)) OpenLink(e.LinkText);
            };
        }
        var glyph = icon switch
        {
            MessageBoxIcon.Error => AppIcon.Error,
            MessageBoxIcon.Warning => AppIcon.Warning,
            MessageBoxIcon.Question => AppIcon.Question,
            _ when detectLinks && useSlimScrollBar => AppIcon.Key,
            _ when !showButtons => AppIcon.Link,
            _ => AppIcon.Information
        };
        var heading = new DialogHeader(caption, glyph);

        Control content = _messageBox;
        if (showScrollbar)
        {
            var host = SlimRichTextBoxHost.Create(_messageBox);
            _messageScrollBar = host.Controls.OfType<SlimRichTextBoxScrollBar>().Single();
            content = host;
        }
        _footer = showButtons ? CreateButtonsPanel(buttons, defaultButton, icon) : null;
        SetDialogContent(heading, content, _footer, showScrollbar);
        if (!showButtons)
        {
            KeyPreview = true;
            KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.Escape) return;
                e.Handled = true;
                Close();
            };
        }
        Shown += (_, _) =>
        {
            if (showButtons) (AcceptButton as Control)?.Focus();
            else heading.FocusCloseButton();
        };
        NativeWindowTheme.ApplyControls(this);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // Use the laid-out RichEdit lines, including bold headings and wrapped item IDs.
        if (_messageBox.TextLength == 0) return;
        var last = _messageBox.GetPositionFromCharIndex(_messageBox.TextLength - 1).Y;
        var first = _messageBox.GetPositionFromCharIndex(0).Y;
        var extra = last - first + _messageBox.Font.Height + LogicalToDeviceUnits(8) - _messageBox.ClientSize.Height;
        var limit = Math.Min(LogicalToDeviceUnits(612), Screen.FromControl(this).WorkingArea.Height - LogicalToDeviceUnits(24));
        if (Height > limit) Height = limit;
        else if (extra > 0 && Height + extra <= limit) Height += extra;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        _messageScrollBar?.ScrollWheel(e);
        base.OnMouseWheel(e);
    }

    internal static DialogResult Show(
        IWin32Window? owner,
        string text,
        string caption,
        MessageBoxButtons buttons,
        MessageBoxIcon icon,
        MessageBoxDefaultButton defaultButton = MessageBoxDefaultButton.Button1,
        bool showScrollbar = true,
        IReadOnlyList<DialogTextEmphasis>? emphasis = null,
        int minimumHeight = 204,
        bool showButtons = true,
        bool useSlimScrollBar = false,
        bool detectLinks = false,
        GuideTopic? guide = null)
    {
        using var dialog = new SelectableMessageDialog(
            text,
            caption,
            buttons,
            icon,
            defaultButton,
            showScrollbar,
            emphasis,
            minimumHeight,
            showButtons,
            useSlimScrollBar,
            detectLinks);
        if (guide.HasValue && buttons == MessageBoxButtons.OK && dialog._footer is { } footer)
        {
            var link = new GuideLink("MessageGuide");
            link.SetTopic(guide);
            footer.Controls.Add(link, 0, 0);
        }
        if (owner is null)
        {
            dialog.StartPosition = FormStartPosition.CenterScreen;
            return dialog.ShowDialog();
        }

        return dialog.ShowDialog(owner);
    }

    private static void OpenLink(string linkText)
    {
        var target = linkText.Contains('@') && !linkText.Contains("://", StringComparison.Ordinal)
            ? "mailto:" + linkText
            : linkText;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target)
            {
                UseShellExecute = true
            });
        }
        catch
        {
            // The address remains selectable and copyable if no handler is registered.
        }
    }

    private DialogFooter CreateButtonsPanel(MessageBoxButtons buttons, MessageBoxDefaultButton defaultButton, MessageBoxIcon icon)
    {
        if (buttons == MessageBoxButtons.YesNo)
        {
            var cancel = CreateButton(UiText.Get("App.SelectableMessageDialog.Cancel"), DialogResult.No);
            var confirm = CreateButton(UiText.Get("App.SelectableMessageDialog.Confirm"), DialogResult.Yes,
                primary: icon != MessageBoxIcon.Warning, destructive: icon == MessageBoxIcon.Warning);
            CancelButton = cancel;
            AcceptButton = defaultButton == MessageBoxDefaultButton.Button2 ? cancel : confirm;
            return new DialogFooter(confirm, cancel);
        }

        var ok = CreateButton(UiText.Get("App.SelectableMessageDialog.OK"), DialogResult.OK, primary: true);
        AcceptButton = CancelButton = ok;
        return new DialogFooter(ok);
    }

    private static Button CreateButton(string text, DialogResult result, bool primary = false, bool destructive = false)
    {
        var button = new ThemedButton { Text = text, DialogResult = result };
        UiTheme.StyleButton(button, primary, destructive);
        if (primary) button.Kind = ThemedButtonKind.DialogPrimary;
        button.CornerRadius = 8;
        return button;
    }

    private static int CalculateHeight(string text, Font font, int width, bool showButtons, int minimumHeight)
    {
        var measured = TextRenderer.MeasureText(text, font, new Size(width - 92, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl);
        var chrome = DialogHeader.BarHeight + (showButtons ? DialogFooter.BarHeight : 0);
        return Math.Max(minimumHeight, Math.Min(610, chrome + 2 * CardInset.Vertical + measured.Height + 18));
    }

    private void FormatMessage(MessageBoxIcon icon)
    {
        // Style the original ranges so selection, links and clipboard text stay intact.
        var box = _messageBox;
        using var heading = UiTheme.CreateFont(11.5F);
        using var strong = UiTheme.CreateFont(box.Font.Size);
        // RichEdit uses one character per paragraph even when input comes from a CRLF resource.
        var lines = box.Text.ReplaceLineEndings("\n").Split('\n');
        var offset = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            if (i > 0) offset += lines[i - 1].Length + 1;
            var line = lines[i];
            if (line.Length == 0) continue;
            var marker = ListMarker(line);
            var separator = line.IndexOfAny(['：', ':']);
            if (marker > 0)
            {
                Highlight(marker, strong, UiTheme.Accent);
                box.SelectionHangingIndent = box.LogicalToDeviceUnits(marker == 1 ? 14 : 20);
            }
            else if (i + 1 < lines.Length && ListMarker(lines[i + 1]) > 0)
                Highlight(line.Length, heading, UiTheme.Accent);
            else if (line.StartsWith('[') && line.IndexOf(']') is > 1 and < 40)
            {
                Highlight(line.IndexOf(']') + 1, strong, UiTheme.Accent);
                box.SelectionBackColor = UiTheme.SurfaceRaised;
            }
            else if (separator is > 1 and < 24 && !line.AsSpan(separator).StartsWith("://") && char.IsLetter(line[0]))
                Highlight(separator + 1, strong, UiTheme.Accent);
            else if (i == 0 && icon == MessageBoxIcon.Error)
                Highlight(line.Length, heading, UiTheme.Text);
            else if ((i == 0 || lines[i - 1].Length == 0) && i + 1 < lines.Length && lines[i + 1].Length > 0)
                Highlight(line.Length, strong, UiTheme.Text);

            void Highlight(int length, Font font, Color color)
            {
                box.Select(offset, length);
                box.SelectionFont = font;
                box.SelectionColor = color;
            }
        }
        box.Select(0, 0);

        static int ListMarker(string line) => line switch
        {
            ['•', ' ', ..] => 1,
            [>= '0' and <= '9', '.', ' ', ..] => 2,
            _ => 0
        };
    }
}
