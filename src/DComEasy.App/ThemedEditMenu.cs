using System.Runtime.InteropServices;
using DComEasy.Core.Localization;

namespace DComEasy.App;

// Native edit menus use the OS menu font instead of the edit control's font.
// Only supply a menu where the application has not already supplied one.
internal static class ThemedEditMenu
{
    internal static void AttachTree(Control root)
    {
        var attached = new HashSet<Control>();
        Attach(root);
        void Attach(Control control)
        {
            if (!attached.Add(control)) return;
            control.ControlAdded += (_, e) => { if (e.Control is { } child) Attach(child); };
            control.Disposed += (_, _) => attached.Remove(control);
            if (control is TextBoxBase text && text.ContextMenuStrip is null) AttachEdit(text);
            foreach (Control child in control.Controls) Attach(child);
        }
    }

    private static void AttachEdit(TextBoxBase text)
    {
        var menu = new ContextMenuStrip { Font = UiTheme.BodyFont() };
        bool Password() => text is TextBox box && (box.UseSystemPasswordChar || box.PasswordChar != '\0');
        bool Writable() => text.Enabled && !text.ReadOnly;
        bool Selected() => text.SelectionLength > 0;
        var undo = Add("Undo", "App.Edit.Undo", () => { if (Writable() && text.CanUndo) text.Undo(); });
        menu.Items.Add(new ToolStripSeparator());
        var cut = Add("Cut", "App.Edit.Cut", () => { if (Writable() && !Password()) text.Cut(); });
        var copy = Add("Copy", "App.Grid.Copy", () => { if (!Password()) text.Copy(); });
        var paste = Add("Paste", "App.Edit.Paste", () => { if (Writable()) text.Paste(); });
        // SelectedText's setter clears the native undo buffer. WM_CLEAR keeps
        // the same undo behavior as the original edit menu, without a clipboard write.
        var delete = Add("Delete", "App.Edit.Delete", () =>
        {
            if (Writable() && Selected()) SendMessage(text.Handle, 0x0303 /* WM_CLEAR */, IntPtr.Zero, IntPtr.Zero);
        });
        menu.Items.Add(new ToolStripSeparator());
        var all = Add("SelectAll", "App.Grid.SelectAll", text.SelectAll);
        menu.Opening += (_, _) =>
        {
            undo.Enabled = Writable() && text.CanUndo;
            cut.Enabled = Writable() && Selected() && !Password();
            copy.Enabled = Selected() && !Password();
            paste.Enabled = Writable();
            delete.Enabled = Writable() && Selected();
            all.Enabled = text.TextLength > 0;
        };
        text.ContextMenuStrip = menu;
        text.Disposed += (_, _) => menu.Dispose();

        ToolStripMenuItem Add(string name, string key, Action action)
        {
            var item = UiBindings.Bind(new ToolStripMenuItem { Name = "Edit" + name }, "Text", () => UiText.Get(key));
            item.Click += (_, _) =>
            {
                try { action(); }
                catch (ExternalException)
                {
                    SelectableMessageDialog.Show(text.FindForm(), UiText.Get("App.Edit.ClipboardBusy"),
                        UiText.Get(key), MessageBoxButtons.OK, MessageBoxIcon.Information, guide: GuideTopic.Clipboard);
                }
            };
            menu.Items.Add(item);
            return item;
        }
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}
