using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private static TableLayoutPanel ToolPage(Func<string> title, Control status, int settingsHeight, Control settings, Control results)
    {
        var page = ToolPageFrame(title, status, 3);
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, settingsHeight));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        settings.Margin = new Padding(0, 0, 0, 16);
        page.Controls.Add(settings, 0, 1);
        page.Controls.Add(results, 0, 2);
        return page;
    }

    private static TableLayoutPanel ToolPageFrame(Func<string> title, Control? status, int rowCount, Control? actions = null)
    {
        var page = PageLayout(CreateWorkbenchHeader(title, status, actions), rowCount);
        return page;
    }

    private static Control ToolField(Func<string> title, Control input)
    {
        var field = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = UiTheme.Surface,
            ColumnCount = 1, RowCount = 2, Margin = Padding.Empty
        };
        field.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        field.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        field.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var label = UiBindings.Bind(new Label
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty,
            ForeColor = UiTheme.MutedText, TextAlign = ContentAlignment.TopLeft
        }, "Text", title);
        var shell = InputShell(input);
        shell.Margin = Padding.Empty;
        field.Controls.Add(label, 0, 0);
        field.Controls.Add(shell, 0, 1);
        UiBindings.Bind(input, "AccessibleName", title);
        return field;
    }

    private static TableLayoutPanel ToolFieldRow(params (Control Field, float Width, bool Fixed)[] fields)
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = UiTheme.Surface,
            ColumnCount = fields.Length * 2 - 1, RowCount = 1, Margin = Padding.Empty
        };
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (var index = 0; index < fields.Length; index++)
        {
            if (index > 0) row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 16));
            row.ColumnStyles.Add(new ColumnStyle(fields[index].Fixed ? SizeType.Absolute : SizeType.Percent, fields[index].Width));
            row.Controls.Add(fields[index].Field, index * 2, 0);
        }
        return row;
    }

    private static Control ToolCard(Func<string> title, Func<string> hint, Control fields, Button? action = null,
        bool actionInHeader = false, AppIcon titleGlyph = AppIcon.None)
    {
        var hasHint = !string.IsNullOrWhiteSpace(hint());
        var card = new ThemedPanel { Dock = DockStyle.Fill, Padding = new Padding(16), Margin = Padding.Empty };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, BackColor = UiTheme.Surface,
            ColumnCount = actionInHeader && action is not null ? 2 : 1,
            RowCount = action is null || actionInHeader ? 3 : 4, Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (actionInHeader && action is not null) layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 164));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, actionInHeader || !hasHint ? 36 : 24));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, hasHint ? 28 : 0));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        if (action is not null && !actionInHeader) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        var titleLabel = UiBindings.Bind(new Label
        {
            Dock = DockStyle.Fill, Font = UiTheme.SectionTitleFont(), ForeColor = UiTheme.Text, Margin = Padding.Empty,
            TextAlign = actionInHeader ? ContentAlignment.MiddleLeft : ContentAlignment.TopLeft
        }, "Text", title);
        if (titleGlyph == AppIcon.None)
        {
            layout.Controls.Add(titleLabel, 0, 0);
        }
        else
        {
            var titleRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, BackColor = UiTheme.Surface,
                ColumnCount = 2, RowCount = 1, Margin = Padding.Empty
            };
            titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
            titleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            titleRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            titleRow.Controls.Add(new AppIconControl(titleGlyph, UiTheme.Accent, 18)
            {
                Name = "ToolCardTitleIcon", Dock = DockStyle.Fill, Margin = Padding.Empty,
            }, 0, 0);
            titleLabel.TextAlign = ContentAlignment.MiddleLeft;
            titleRow.Controls.Add(titleLabel, 1, 0);
            layout.Controls.Add(titleRow, 0, 0);
        }
        layout.Controls.Add(UiBindings.Bind(new Label
        {
            Dock = DockStyle.Fill, ForeColor = UiTheme.FaintText, Margin = Padding.Empty
        }, "Text", hint), 0, 1);
        layout.Controls.Add(fields, 0, 2);
        if (actionInHeader && action is not null)
        {
            layout.SetColumnSpan(layout.GetControlFromPosition(0, 1)!, 2);
            layout.SetColumnSpan(fields, 2);
        }
        if (action is not null)
        {
            action.AutoSize = false;
            action.MinimumSize = new Size(152, 36);
            action.Size = new Size(152, 36);
            action.Margin = actionInHeader ? new Padding(12, 0, 0, 0) : Padding.Empty;
            action.Anchor = (actionInHeader ? AnchorStyles.Top : AnchorStyles.Bottom) | AnchorStyles.Right;
            layout.Controls.Add(action, actionInHeader ? 1 : 0, actionInHeader ? 0 : 3);
        }
        card.Controls.Add(layout);
        return card;
    }
}
