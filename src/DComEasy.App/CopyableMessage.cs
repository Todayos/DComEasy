using System.Runtime.InteropServices;
using DComEasy.Core.Localization;

namespace DComEasy.App;

internal static class CopyableMessage
{
    internal static void Attach(Control control, Func<string>? fullText = null)
    {
        var menu = control.ContextMenuStrip ?? new ContextMenuStrip();
        menu.Font = UiTheme.BodyFont();
        if (menu.Items.Find("CopyMessage", false).Length > 0) return;
        control.Disposed += (_, _) => menu.Dispose();
        var copy = UiBindings.Bind(new ToolStripMenuItem { Name = "CopyMessage",
            ShowShortcutKeys = false }, "Text",
            () => UiText.Get("App.Grid.Copy"));
        copy.Click += (_, _) => Copy();
        menu.Items.Add(copy);
        if (control is TextBoxBase text)
        {
            text.ShortcutsEnabled = true;
            var all = UiBindings.Bind(new ToolStripMenuItem { Name = "SelectAllMessage", ShowShortcutKeys = false }, "Text",
                () => UiText.Get("App.Grid.SelectAll"));
            all.Click += (_, _) => text.SelectAll();
            menu.Items.Add(all);
        }
        if (control is not RichTextBox || control is ConnectionDetailsBox)
        {
            var details = UiBindings.Bind(new ToolStripMenuItem { Name = "MessageDetails" }, "Text",
                () => UiText.Get("App.Copy.FullMessage"));
            details.Click += (_, _) => SelectableMessageDialog.Show(control.FindForm(), fullText?.Invoke() ?? control.Text,
                UiText.Get("App.Copy.FullMessage"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            menu.Items.Add(details);
        }
        menu.Opening += (_, _) => copy.Enabled = control.Text.Length > 0;
        control.ContextMenuStrip = menu;
        control.KeyDown += (_, e) =>
        {
            if (e.KeyData != (Keys.Control | Keys.C)) return;
            Copy(); e.Handled = true; e.SuppressKeyPress = true;
        };

        void Copy()
        {
            var value = control is TextBoxBase { SelectionLength: > 0 } selectedTextBox
                ? selectedTextBox.SelectedText : fullText?.Invoke() ?? control.Text;
            if (value.Length == 0) return;
            try { Clipboard.SetDataObject(value, copy: true, retryTimes: 5, retryDelay: 50); }
            catch (ExternalException)
            {
                SelectableMessageDialog.Show(control.FindForm(), UiText.Get("App.Grid.ClipboardBusy"),
                    UiText.Get("App.Grid.Copy"), MessageBoxButtons.OK, MessageBoxIcon.Information, guide: GuideTopic.Clipboard);
            }
        }
    }
}
