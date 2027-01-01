using DComEasy.Core.Localization;

namespace DComEasy.App;

internal sealed class ConnectionDetailsBox : RichTextBox
{
    internal ConnectionDetailsBox(string name)
    {
        Name = name;
        Dock = DockStyle.Fill;
        DetectUrls = false;
        ReadOnly = true;
        WordWrap = true;
        ScrollBars = RichTextBoxScrollBars.None;
        Margin = new Padding(4);
        UiTheme.StyleTextBox(this, logOutput: true);
        Font = UiTheme.CreateFont(10F);
    }

    internal void ShowReport(ConnectionHistoryEntry? entry, string details, bool success)
    {
        // History also contains older plain-text reports, with both LF and CRLF endings.
        var blocks = details.ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        var raw = UiText.Get("App.Connection.OriginalError");
        var suggestions = UiText.Get("App.Connection.Recommendations");
        var network = UiText.Get("App.Connection.NetworkChecks");
        var execution = UiText.Get("App.Connection.ExecutionInfo");
        using var heading = UiTheme.CreateFont(11.5F, FontStyle.Bold);
        Clear();
        var parametersShown = false;
        for (var i = 0; i < blocks.Length; i++)
        {
            var lines = blocks[i].Split('\n');
            var title = lines[0];
            if (title == raw || title == execution) Parameters();
            var color = i != 0 ? UiTheme.Accent : success ? UiTheme.Success
                : entry?.CancelledAfter is not null ? UiTheme.MutedText : UiTheme.Red;
            if (TextLength > 0) AppendText("\n\n");
            for (var line = 0; line < lines.Length; line++)
            {
                if (line != 0) AppendText("\n");
                var value = lines[line];
                var split = title == raw || title == suggestions ? -1 : FieldSeparator(value);
                if (line == 0 && (i == 0 || title == network || title == suggestions || title == raw || title == execution))
                    Write(value, color, heading);
                else if (split > 0)
                    Field(value[..(split + 1)], value[(split + 1)..].TrimStart());
                else
                    Write(value, title == raw ? UiTheme.MutedText : UiTheme.Text, Font);
            }
        }
        Parameters();
        Select(0, 0);
        ScrollToCaret();

        void Parameters()
        {
            if (entry is null || parametersShown) return;
            parametersShown = true;
            Write("\n\n" + UiText.Get("App.Connection.Parameters"), UiTheme.Accent, heading);
            Field("\n" + UiText.Get("App.History.Time"), $"{entry.StartedAt:yyyy-MM-dd HH:mm:ss zzz}");
            Field("\n" + UiText.Get("App.History.Host"), entry.Host);
            Field("\n" + UiText.Get("App.History.Port"), entry.Port);
            if (!string.IsNullOrWhiteSpace(entry.ProgId)) Field("\nProgID", entry.ProgId);
            if (!string.IsNullOrWhiteSpace(entry.Clsid)) Field("\nCLSID", entry.Clsid);
            Field("\n" + UiText.Get("App.History.User"), entry.UserName);
        }
    }

    private static int FieldSeparator(string text)
    {
        var index = text.IndexOf('：');
        if (index < 0) index = text.IndexOf(": ", StringComparison.Ordinal);
        return index is > 0 and <= 24 && !char.IsDigit(text[0]) ? index : -1;
    }

    private void Field(string label, string value)
    {
        Write(label, UiTheme.MutedText, Font);
        SelectionTabs = [LogicalToDeviceUnits(UiText.Culture.Name == "zh-CN" ? 132 : 184)];
        Write("\t" + value, UiTheme.Text, Font);
    }

    private void Write(string text, Color color, Font font)
    {
        SelectionFont = font;
        SelectionColor = color;
        AppendText(text);
    }
}
