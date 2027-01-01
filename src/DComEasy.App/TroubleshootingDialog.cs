using DComEasy.Core.Localization;
using System.Runtime.InteropServices;

namespace DComEasy.App;

internal sealed class GuideLink : LinkLabel
{
    private GuideTopic? _topic;

    internal GuideLink(string name)
    {
        Name = name;
        AutoSize = true;
        Anchor = AnchorStyles.Left;
        Margin = new Padding(8, 0, 8, 0);
        Font = UiTheme.GridFont();
        LinkColor = VisitedLinkColor = UiTheme.Accent;
        ActiveLinkColor = UiTheme.PrimaryPressed;
        LinkBehavior = LinkBehavior.NeverUnderline;
        UiBindings.Bind(this, "Text", () => UiText.Get("App.Guide.View"));
        Visible = false;
        LinkClicked += (_, _) =>
        {
            if (_topic is { } topic) TroubleshootingDialog.Open(this, topic);
        };
    }

    internal void SetTopic(GuideTopic? topic)
    {
        _topic = topic;
        Visible = topic.HasValue;
    }
}

internal sealed class TroubleshootingDialog : RoundedDialog
{
    private readonly Panel _body = new() { AutoScroll = true, BackColor = UiTheme.Surface };
    private readonly System.Windows.Forms.Timer _feedback = new() { Interval = 2000 };

    internal static void Open(Control owner, GuideTopic topic)
    {
        using var dialog = new TroubleshootingDialog(topic);
        dialog.ShowDialog(owner.FindForm() ?? owner);
    }

    internal TroubleshootingDialog(GuideTopic topic)
    {
        string Section(string section) => UiText.Get($"App.Guide.{topic}.{section}");
        Text = Section("Title");
        Name = "TroubleshootingDialog";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        ShowIcon = false;
        MaximizeBox = MinimizeBox = false;
        Font = UiTheme.CreateFont(10, FontStyle.Regular);
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        NativeWindowTheme.ApplyTitleBar(this);
        var close = new ThemedButton { Text = UiText.Get("App.Guide.Close"), DialogResult = DialogResult.Cancel };
        UiTheme.StyleButton(close, primary: true);
        close.Kind = ThemedButtonKind.DialogPrimary;
        close.CornerRadius = 8;
        AcceptButton = CancelButton = close;
        var header = new DialogHeader(Text, AppIcon.Warning);
        var y = 0;
        const int width = 534;
        void Line(string text, Color color, bool strong = false, int indent = 0)
        {
            var label = new Label
            {
                Text = text, AutoSize = true, MaximumSize = new Size(width - indent, 0),
                Location = new Point(indent, y), ForeColor = color, UseMnemonic = false,
                Font = strong ? UiTheme.CreateFont(10) : Font, Margin = Padding.Empty
            };
            _body.Controls.Add(label);
            y += Math.Max(22, label.PreferredHeight) + 4;
        }

        void Heading(string key)
        {
            if (y > 0)
            {
                y += 7;
                _body.Controls.Add(new Panel { Bounds = new Rectangle(0, y, width, 1), BackColor = UiTheme.Border });
                y += 12;
            }
            Line(UiText.Get("App.Guide." + key), UiTheme.Accent, strong: true);
        }

        Heading("Problem");
        var problem = Section("Problem").Split('\n');
        Line(problem[0], UiTheme.Text);
        foreach (var note in problem.Skip(1)) Line(note, UiTheme.MutedText);

        Heading("Steps");
        var steps = Section("Steps").Split('\n');
        for (var i = 0; i < steps.Length; i++)
        {
            y += 5;
            _body.Controls.Add(new StepBadge(i + 1, subtle: true)
            {
                Bounds = new Rectangle(1, y, 22, 22)
            });
            if (steps[i].Contains('['))
            {
                var keys = KeySequence(steps[i], width - 30);
                keys.Location = new Point(30, y);
                _body.Controls.Add(keys);
                y += keys.PreferredSize.Height + 4;
            }
            else Line(steps[i], UiTheme.Text, indent: 30);
            if (GuideTopics.Command(topic, i + 1) is { } command)
            {
                var strip = CommandStrip(command);
                strip.Bounds = new Rectangle(30, y + 3, width - 30, 42);
                _body.Controls.Add(strip);
                y += 51;
            }
        }
        Heading("Verify");
        foreach (var line in Section("Verify").Split('\n')) Line(line, UiTheme.Text);

        var workingHeight = Screen.FromPoint(Cursor.Position).WorkingArea.Height * 96 / DeviceDpi;
        var height = y + DialogHeader.BarHeight + DialogFooter.BarHeight + 4 * CardInset.Top + Padding.Vertical;
        var visibleHeight = Math.Min(height, Math.Max(320, workingHeight - 40));
        var scroll = visibleHeight < height;
        ClientSize = new Size(width + 4 * CardInset.Left + 6 + (scroll ? SystemInformation.VerticalScrollBarWidth : 0), visibleHeight);
        SetDialogContent(header, _body, new DialogFooter(close), scroll);
    }

    private FlowLayoutPanel KeySequence(string step, int width)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MaximumSize = new Size(width, 0), AccessibleName = step.Replace("[", "").Replace("]", "")
        };
        foreach (var token in step.Split('[', ']'))
        {
            var key = row.Controls.Count % 2 == 1;
            var part = new Label
            {
                Text = token, AutoSize = true, UseMnemonic = false, Margin = Padding.Empty,
                Padding = key ? new Padding(4, 1, 4, 1) : Padding.Empty,
                Font = key ? UiTheme.GridFont() : Font, Anchor = AnchorStyles.Left,
                BackColor = key ? UiTheme.Window : UiTheme.Surface
            };
            if (key) part.Paint += (_, e) =>
                ControlPaint.DrawBorder(e.Graphics, part.ClientRectangle, UiTheme.BorderStrong, ButtonBorderStyle.Solid);
            row.Controls.Add(part);
        }
        return row;
    }

    private Control CommandStrip(string command)
    {
        var strip = new ThemedPanel { BackColor = UiTheme.Window, Padding = new Padding(6, 4, 6, 4) };
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = strip.BackColor, ColumnCount = 3, RowCount = 1
        };
        strip.Controls.Add(panel);
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 30));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var code = new TextBox
        {
            Text = command, ReadOnly = true, Anchor = AnchorStyles.Left | AnchorStyles.Right,
            BorderStyle = BorderStyle.None, BackColor = panel.BackColor, ForeColor = UiTheme.Text,
            Font = new Font("Consolas", 10.5F, FontStyle.Bold), AccessibleName = command
        };
        var copy = new ThemedButton { Name = "CopyGuideCommand", Icon = ThemedButtonIcon.Copy };
        UiTheme.StyleButton(copy);
        copy.Kind = ThemedButtonKind.Command;
        copy.CornerRadius = 5;
        copy.MinimumSize = new Size(100, 30);
        copy.Height = 30;
        copy.Padding = new Padding(8, 0, 8, 0);
        copy.Margin = Padding.Empty;
        copy.Anchor = AnchorStyles.Right;
        void Reset()
        {
            copy.Text = UiText.Get("App.Guide.Copy");
            copy.ForeColor = UiTheme.Accent;
        }
        Reset();
        _feedback.Tick += (_, _) => { _feedback.Stop(); Reset(); };
        copy.Click += (_, _) =>
        {
            _feedback.Stop();
            try
            {
                Clipboard.SetText(command);
                copy.Text = UiText.Get("App.Guide.Copied");
                copy.ForeColor = UiTheme.Success;
            }
            catch (ExternalException)
            {
                code.Focus();
                code.SelectAll();
                copy.Text = UiText.Get("App.Guide.ManualCopy");
                copy.ForeColor = UiTheme.Red;
            }
            _feedback.Start();
        };
        panel.Controls.Add(new Label
        {
            Text = ">_", ForeColor = UiTheme.MutedText, Font = code.Font, AutoSize = true,
            Anchor = AnchorStyles.None
        }, 0, 0);
        panel.Controls.Add(code, 1, 0);
        panel.Controls.Add(copy, 2, 0);
        return strip;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _feedback.Dispose();
        base.Dispose(disposing);
    }
}
