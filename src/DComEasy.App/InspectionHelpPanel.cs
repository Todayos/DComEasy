using DComEasy.Core.Localization;
using System.Runtime.InteropServices;

namespace DComEasy.App;

internal sealed class InspectionHelpPanel : Panel
{
    private readonly System.ComponentModel.Container _components = new();
    private readonly Action _openConfiguration;
    private readonly Label _topicTitle;
    private readonly TextBox _introduction;
    private readonly TextBox _steps;
    private readonly Label _pathCaption;
    private readonly TextBox _path;
    private readonly Panel _scrollHost;
    private readonly TableLayoutPanel _layout;
    private readonly TableLayoutPanel _faq;
    private readonly RowStyle _introRow;
    private readonly RowStyle _stepsRow;
    private readonly RowStyle _pathRow;
    private int _topicIndex = 1;

    internal InspectionHelpPanel(Action goBack, Action openConfiguration)
    {
        _openConfiguration = openConfiguration;
        Name = "InspectionHelpPanel";
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        Padding = new Padding(1);
        BackColor = UiTheme.Border;

        var back = new LinkLabel
        {
            Name = "InspectionHelpBack", AutoSize = true, Anchor = AnchorStyles.Left,
            LinkColor = UiTheme.Accent, ActiveLinkColor = UiTheme.PrimaryPressed,
            VisitedLinkColor = UiTheme.Accent, LinkBehavior = LinkBehavior.HoverUnderline,
            Font = UiTheme.BodyFont(strong: true), Margin = Padding.Empty, TabStop = true
        };
        back.LinkClicked += (_, _) => goBack();
        var heading = new Label
        {
            Dock = DockStyle.Fill, Font = UiTheme.SectionTitleFont(), ForeColor = UiTheme.Text,
            Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleCenter
        };

        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
            Margin = Padding.Empty, Padding = Padding.Empty, BackColor = UiTheme.Surface
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.Controls.Add(back, 0, 0);
        header.Controls.Add(heading, 1, 0);

        _topicTitle = new Label
        {
            Name = "InspectionHelpTopicTitle", Dock = DockStyle.Fill,
            Font = UiTheme.SectionTitleFont(), ForeColor = UiTheme.Text,
            Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft
        };
        _introduction = ReadOnlyTextBox("InspectionHelpIntroduction", UiTheme.MutedText);
        _steps = ReadOnlyTextBox("InspectionHelpSteps", UiTheme.Text);
        _faq = BuildFaq();
        _pathCaption = new Label
        {
            Dock = DockStyle.Fill, Font = UiTheme.GridFont(strong: true),
            ForeColor = UiTheme.FaintText, Margin = Padding.Empty,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _path = ReadOnlyTextBox("InspectionHelpPath", UiTheme.Text);
        _path.Font = UiTheme.GridFont(strong: true);
        _path.BackColor = UiTheme.SurfaceRaised;
        _path.Multiline = false;
        _path.WordWrap = false;
        _path.Dock = DockStyle.None;
        _path.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        var codeContent = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, ColumnCount = 2, RowCount = 1,
            Padding = new Padding(10, 3, 5, 3), BackColor = UiTheme.SurfaceRaised
        };
        codeContent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        codeContent.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        codeContent.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        codeContent.Controls.Add(_path, 0, 0);
        var codeSurface = new ThemedPanel
        {
            Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10),
            Padding = new Padding(2), BackColor = UiTheme.SurfaceRaised,
            OutlineColor = UiTheme.SurfaceRaised
        };
        codeSurface.Controls.Add(codeContent);

        var copy = new ThemedButton
        {
            Name = "InspectionHelpCopy", Dock = DockStyle.Fill, Margin = Padding.Empty,
            Icon = ThemedButtonIcon.Copy, IconOnly = true, TabStop = true
        };
        UiTheme.StyleButton(copy);
        copy.Kind = ThemedButtonKind.Ghost;
        copy.AutoSize = false;
        copy.MinimumSize = new Size(32, 32);
        copy.Padding = Padding.Empty;
        copy.Dock = DockStyle.None;
        copy.Anchor = AnchorStyles.None;
        copy.Size = new Size(32, 32);
        copy.Click += (_, _) => CopyText(_path.Text);
        copy.Margin = Padding.Empty;
        codeContent.Controls.Add(copy, 1, 0);

        var configure = new ThemedButton
        {
            Name = "InspectionHelpOpenConfiguration", Dock = DockStyle.Fill,
            Margin = Padding.Empty, Icon = ThemedButtonIcon.Play
        };
        UiTheme.StyleButton(configure, primary: true);
        configure.Click += (_, _) => _openConfiguration();
        _layout = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, Height = 580, ColumnCount = 1, RowCount = 9,
            Margin = Padding.Empty, Padding = Padding.Empty, BackColor = UiTheme.Surface
        };
        _layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
        _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
        _introRow = new RowStyle(SizeType.Absolute, 76F);
        _layout.RowStyles.Add(_introRow);
        _stepsRow = new RowStyle(SizeType.Absolute, 190F);
        _layout.RowStyles.Add(_stepsRow);
        _layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
        _pathRow = new RowStyle(SizeType.Absolute, 78F);
        _layout.RowStyles.Add(_pathRow);
        _layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
        _layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _layout.Controls.Add(header, 0, 0);
        _layout.Controls.Add(_topicTitle, 0, 1);
        _layout.Controls.Add(_introduction, 0, 2);
        _layout.Controls.Add(_steps, 0, 3);
        _layout.Controls.Add(_faq, 0, 4);
        _layout.Controls.Add(_pathCaption, 0, 5);
        _layout.Controls.Add(codeSurface, 0, 6);
        _layout.Controls.Add(configure, 0, 7);
        _scrollHost = new Panel
        {
            Name = "InspectionHelpScrollHost", AutoScroll = true,
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(16),
            BackColor = UiTheme.Surface
        };
        _scrollHost.Controls.Add(_layout);
        Controls.Add(_scrollHost);

        CopyableMessage.Attach(_introduction);
        CopyableMessage.Attach(_steps);
        CopyableMessage.Attach(_path);
        UiBindings.BindAction(this, "InspectionHelpText", RefreshText);
        UiBindings.Bind(back, nameof(LinkLabel.Text), () => UiText.Get("App.Inspection.Help.Back"));
        UiBindings.Bind(heading, nameof(Label.Text), () => UiText.Get("App.Inspection.Help.Title"));
        UiBindings.Bind(copy, nameof(Control.AccessibleName), () => UiText.Get("App.Grid.Copy"));
        var copyToolTip = new ThemedToolTip(_components);
        UiBindings.BindAction(copy, "InspectionHelpCopyToolTip",
            () => copyToolTip.SetToolTip(copy, UiText.Get("App.Grid.Copy")));
        UiBindings.Bind(configure, nameof(Button.Text), () => UiText.Get("App.Inspection.Help.OpenConfiguration"));
        RefreshText();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _components.Dispose();
        base.Dispose(disposing);
    }

    internal void ShowTopic(int topicIndex)
    {
        _topicIndex = Math.Clamp(topicIndex, 0, 2);
        RefreshText();
        _scrollHost.AutoScrollPosition = Point.Empty;
    }

    private void RefreshText()
    {
        var number = _topicIndex + 1;
        _topicTitle.Text = UiText.Get($"App.Inspection.Help.Topic{number}");
        var isFaq = number == 3;
        _faq.Visible = isFaq;
        _introduction.Visible = _steps.Visible = !isFaq;
        _introRow.Height = isFaq ? 0 : LogicalToDeviceUnits(76);
        _stepsRow.Height = isFaq ? 0 : LogicalToDeviceUnits(number == 1 ? 142 : 190);
        if (!isFaq)
        {
            _introduction.Text = UiText.Get($"App.Inspection.Help.Topic{number}.Introduction");
            _steps.Text = UiText.Get($"App.Inspection.Help.Topic{number}.Steps")
                .Replace("\n", Environment.NewLine, StringComparison.Ordinal);
        }
        _pathCaption.Text = UiText.Get("App.Inspection.Help.Reference");
        _path.Text = UiText.Get($"App.Inspection.Help.Topic{number}.Reference");
        _pathRow.Height = 52F;
        _layout.PerformLayout();
    }

    private TableLayoutPanel BuildFaq()
    {
        var faq = new TableLayoutPanel
        {
            Name = "InspectionHelpFaq", Dock = DockStyle.Top, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Margin = Padding.Empty
        };
        faq.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        faq.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var topic in new[] { "Expiry", "Repair", "Recreate", "Connection" })
        {
            AddLine(topic, "Question");
            AddLine(topic, "Answer");
            if (topic == "Repair") AddRepairActions();
        }
        return faq;

        void AddRepairActions()
        {
            var directory = AppContext.BaseDirectory;
            var script = Path.Combine(directory, "tools", "Repair-DComEasyOpcUser.ps1");
            // PowerShell treats typographic apostrophes as single quotes too.
            var quotedPath = System.Text.RegularExpressions.Regex.Replace(script, @"['\u2018-\u201B]", "$&$&");
            // PowerShell launched from Explorer normally inherits its non-elevated token.
            var command = @"Start-Process ""$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"" -Verb RunAs "
                + $"-ArgumentList '-NoProfile -NoExit -File \"{quotedPath}\" -Apply'";
            var tip = new ThemedToolTip(_components);
            var open = AddButton("OpenInstallDirectory", "OpenFolder", ThemedButtonIcon.Folder, directory);
            open.Click += (_, _) =>
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(directory) { UseShellExecute = true });
                }
                catch (Exception exception)
                {
                    SelectableMessageDialog.Show(FindForm(), exception.Message, open.Text,
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            AddLine("Repair", "Shell");

            var copy = AddButton("CopyRepairCommand", "Copy", ThemedButtonIcon.Copy, command);
            var reset = new System.Windows.Forms.Timer(_components) { Interval = 1800 };
            reset.Tick += (_, _) =>
            {
                reset.Stop();
                copy.Text = UiText.Get("App.Inspection.Help.Topic3.Repair.Copy");
            };
            copy.Click += (_, _) =>
            {
                if (!CopyText(command)) return;
                copy.Text = UiText.Get("App.Inspection.Help.Topic3.Repair.Copied");
                reset.Stop();
                reset.Start();
            };
            AddLine("Repair", "Run");

            ThemedButton AddButton(string name, string key, ThemedButtonIcon icon, string detail)
            {
                var button = new ThemedButton { Name = name, Icon = icon, AccessibleDescription = detail };
                UiTheme.StyleButton(button);
                button.AutoSize = false;
                button.Dock = DockStyle.Fill;
                button.Margin = new Padding(0, 0, 0, 6);
                UiBindings.Bind(button, nameof(Button.Text), () => UiText.Get($"App.Inspection.Help.Topic3.Repair.{key}"));
                tip.SetToolTip(button, detail);
                faq.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
                faq.Controls.Add(button, 1, faq.RowCount++);
                return button;
            }
        }

        void AddLine(string topic, string role)
        {
            var question = role == "Question";
            var row = faq.RowCount++;
            faq.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (role is "Question" or "Answer")
            {
                var badge = new Label
                {
                    Text = question ? "Q" : "A", Size = new Size(21, 21), Anchor = AnchorStyles.Top,
                    TextAlign = ContentAlignment.MiddleCenter, Font = UiTheme.BodyFont(strong: true),
                    BackColor = question ? UiTheme.PrimaryPressed : UiTheme.SurfaceRaised,
                    ForeColor = question ? UiTheme.Surface : UiTheme.MutedText, Margin = new Padding(0, 0, 7, 0)
                };
                faq.Controls.Add(badge, 0, row);
            }
            var field = ReadOnlyTextBox($"InspectionFaq{role}{topic}",
                question ? UiTheme.PrimaryPressed : UiTheme.Text,
                UiTheme.CreateFont(UiTheme.BodyFontSize, question ? FontStyle.Bold : FontStyle.Regular));
            field.Dock = DockStyle.None;
            field.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            field.AutoSize = false;
            field.Margin = new Padding(0, 2, 0, question || (topic == "Repair" && role != "Run") ? 6 : 16);
            void FitText()
            {
                if (!field.IsHandleCreated || field.TextLength == 0) return;
                var lines = field.GetLineFromCharIndex(field.TextLength - 1) + 1;
                field.Height = lines * field.Font.Height + 2;
            }
            field.HandleCreated += (_, _) => FitText();
            field.SizeChanged += (_, _) =>
            {
                // Let the table finish laying out the new width before sizing wrapped rows.
                if (field.IsHandleCreated) field.BeginInvoke(FitText);
            };
            field.TextChanged += (_, _) => FitText();
            UiBindings.Bind(field, nameof(TextBox.Text), () =>
                UiText.Get($"App.Inspection.Help.Topic3.{topic}.{role}").Replace("\n", Environment.NewLine));
            CopyableMessage.Attach(field);
            faq.Controls.Add(field, 1, row);
        }
    }

    private static TextBox ReadOnlyTextBox(string name, Color color, Font? font = null) => new()
    {
        Name = name, Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
        BorderStyle = BorderStyle.None, BackColor = UiTheme.Surface,
        ForeColor = color, Font = font ?? UiTheme.BodyFont(), Margin = Padding.Empty,
        WordWrap = true, ScrollBars = ScrollBars.None
    };

    private bool CopyText(string text)
    {
        try
        {
            Clipboard.SetDataObject(text, copy: true, retryTimes: 5, retryDelay: 50);
            return true;
        }
        catch (ExternalException)
        {
            SelectableMessageDialog.Show(FindForm(), UiText.Get("App.Grid.ClipboardBusy"),
                UiText.Get("App.Grid.Copy"), MessageBoxButtons.OK, MessageBoxIcon.Information, guide: GuideTopic.Clipboard);
            return false;
        }
    }
}
