using DComEasy.App;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckTemplatePunctuation(MainForm form, string? screenshots)
    {
        Field<TabControl>(form, "MainTabs").SelectedIndex = 1;
        Field<Button>(form, "ConfigurationTemplateButton").PerformClick();
        var content = Descendants(form).Single(control => control.Name == "ConfigurationTemplateContent");
        var descriptions = Descendants(content).OfType<RichTextBox>().ToArray();
        Check(descriptions.Length == 2, "both template operations need their own selectable description");
        var note = Descendants(content).Single(control => control.Name == "TemplateCredentialNote");
        var originalSize = form.Size;
        var card = Descendants(form).Single(control => control.Name == "ConfigurationPlanSection");
        var layout = (TableLayoutPanel)card.Parent!;
        var originalWidth = layout.ColumnStyles[1].Width;
        const string forbidden = "，。；：！？、）》】”’";
        try
        {
            foreach (var language in new[] { "zh-CN", "en-US" })
            {
                SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
                form.Size = form.MinimumSize;
                var failures = new List<string>();
                for (var width = 340; width <= 420; width++)
                {
                    layout.ColumnStyles[1].Width = width;
                    Application.DoEvents();
                    foreach (var description in descriptions)
                    {
                        var end = description.GetPositionFromCharIndex(description.TextLength - 1);
                        if (end.Y + description.Font.Height > description.ClientSize.Height)
                            failures.Add($"width={width}, {description.Name} last line clipped");
                        for (var line = 1; line < description.TextLength; line++)
                        {
                            var start = description.GetFirstCharIndexFromLine(line);
                            if (start < 0) break;
                            while (start < description.TextLength && description.Text[start] is ' ' or '\t') start++;
                            if (start < description.TextLength && forbidden.Contains(description.Text[start]))
                                failures.Add($"width={width}, line={line}, punctuation={description.Text[start]}");
                        }
                    }
                    if (note.Bottom > content.ClientSize.Height)
                        failures.Add($"width={width}, template controls outside the sidebar");
                }
                Check(failures.Count == 0,
                    $"{language}: template text must fit with no closing punctuation at line starts ({string.Join("; ", failures.Take(8))})");
                layout.ColumnStyles[1].Width = originalWidth;
                Application.DoEvents();
                foreach (var button in Descendants(content).OfType<Button>().Where(button => button.Visible))
                    Check(ButtonTextRequiredWidth(button) <= button.ClientSize.Width,
                        $"{language}: template actions must show their complete names without ellipsis ({button.Text})");
                foreach (var key in new[] { "Import", "Export" })
                {
                    var description = descriptions.Single(item => item.Name == $"Template{key}Hint");
                    description.SelectAll();
                    Check(description.ReadOnly && description.ShortcutsEnabled
                        && description.ContextMenuStrip is not null
                        && description.SelectedText.ReplaceLineEndings("\n")
                            == UiText.Get($"App.Template.{key}Hint").ReplaceLineEndings("\n"),
                        $"{language}: {key} must preserve the complete selectable text without hidden characters");
                    description.Select(0, 0);
                }
                if (screenshots is not null)
                {
                    using var frame = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(frame, new Rectangle(Point.Empty, frame.Size));
                    frame.Save(Path.Combine(screenshots, $"{language}-template-punctuation.png"));
                    var bounds = form.RectangleToClient(card.RectangleToScreen(card.ClientRectangle));
                    using var sidebar = frame.Clone(bounds, frame.PixelFormat);
                    sidebar.Save(Path.Combine(screenshots, $"{language}-templates.png"));
                }
            }
        }
        finally
        {
            layout.ColumnStyles[1].Width = originalWidth;
            form.Size = originalSize;
            Field<Button>(form, "ConfigurationChangesTabButton").PerformClick();
        }
    }
}
