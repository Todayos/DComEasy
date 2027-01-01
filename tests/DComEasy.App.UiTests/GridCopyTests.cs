using DComEasy.App;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckGridCopy(string? screenshotDirectory = null)
    {
        using var form = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(), networkTools: new FakeNetworkTools());
        form.Show();
        var selectableGridType = typeof(MainForm).Assembly.GetType("DComEasy.App.TextSelectableDataGridView")!;
        foreach (var table in Descendants(form).OfType<DataGridView>())
            Check(selectableGridType.IsInstanceOfType(table)
                && (table.Name == "ConnectionHistoryGrid" || table.ContextMenuStrip?.Items.Find("CopySelection", false).Length == 1),
                "every displayed table must support text selection and a copy menu by default");
        foreach (var name in new[] { "UserStatusLabel", "_reportSuccessLabel", "ProtocolStatusLabel" })
            Check(Field<Control>(form, name).ContextMenuStrip?.Items.Find("CopyMessage", false).Length == 1,
                name + " must expose copying of complete status/error text");
        var status = Field<RichTextBox>(form, "ConnectionLogTextBox");
        Check(status.ReadOnly && status.Multiline && status.ShortcutsEnabled, "node errors must be directly selectable text");
        var fullError = "ERROR " + new string('错', 300);
        status.Text = fullError;
        status.ContextMenuStrip!.Items.Find("CopyMessage", false)[0].PerformClick();
        var copiedInlineError = Clipboard.GetText();
        Check(copiedInlineError == fullError,
            $"copying a clipped inline error must retain its entire text (selection={status.SelectionStart}:{status.SelectionLength}, copied={copiedInlineError.Length}, expected={fullError.Length})");
        using (var timer = new System.Windows.Forms.Timer { Interval = 30 })
        {
            var inspected = false;
            timer.Tick += (_, _) =>
            {
                var dialog = form.OwnedForms.FirstOrDefault(window => window.GetType().Name == "SelectableMessageDialog");
                if (dialog is null) return;
                timer.Stop();
                var message = Descendants(dialog).OfType<RichTextBox>().Single();
                Check(message.ReadOnly && message.ShortcutsEnabled && message.Text == fullError,
                    "full error dialogs must offer selectable, read-only text");
                message.Select(0, 5);
                message.ContextMenuStrip!.Items.Find("CopyMessage", false)[0].PerformClick();
                var copied = Clipboard.GetText();
                Check(copied == "ERROR", "error dialog copying must respect selected text (selection=" + message.SelectionLength + ", clipboard=" + copied + ")");
                inspected = true;
                dialog.Close();
            };
            timer.Start();
            status.ContextMenuStrip.Items.Find("MessageDetails", false)[0].PerformClick();
            Check(inspected, "inline errors must offer a selectable full-message view");
        }

        Field<Button>(form, "NetworkNavigationButton").PerformClick();
        var grid = Field<DataGridView>(form, "NetworkGrid");
        var fullText = "完整内容 " + new string('x', 160) + "\r\n第二行";
        grid.Rows.Add("目标", "TCP 135", "可访问", "通过", fullText);
        grid.Rows.Add("本机", "TCP 135", "监听中", "信息", "另一行");
        Application.DoEvents();
        foreach (var name in new[] { "InspectionGrid", "NetworkGrid", "PermissionsGrid", "DcomRolePermissionsGrid", "ProtocolsGrid" })
        {
            var list = Field<DataGridView>(form, name);
            Check(list.MultiSelect && list.SelectionMode == DataGridViewSelectionMode.CellSelect,
                name + " must allow individual and multiple cell selection");
            Check(list.ContextMenuStrip?.Items.Find("CopySelection", false).Length == 1,
                name + " must have its own copy menu instead of the window menu");
        }
        var inspection = Field<DataGridView>(form, "InspectionGrid");
        var services = inspection.ContextMenuStrip?.Items.Find("OpenWindowsServices", false).SingleOrDefault();
        var servicesSeparator = inspection.ContextMenuStrip?.Items.Find("OpenWindowsServicesSeparator", false).SingleOrDefault();
        Check(services is not null && !Descendants(form).Any(control => control.Name == "InspectionRelatedActionButton"),
            "Windows Services must remain available from the diagnosis table menu without restoring the removed related-actions button");
        inspection.ContextMenuStrip!.Show(inspection, new Point(8, 8));
        Application.DoEvents();
        Check(services is { Visible: false } && servicesSeparator is { Visible: false },
            "the conditional Windows Services entry must not leave an orphan separator for non-OPCEnum rows");
        inspection.ContextMenuStrip.Close();
        grid.CurrentCell = grid[4, 0];
        grid.ClearSelection();
        grid[4, 0].Selected = true;
        var content = grid.GetClipboardContent()?.GetText(TextDataFormat.UnicodeText);
        Check(content is not null && content.Contains(fullText) && !content.Contains("TCP 135"),
            "copying one cell must retain full multiline text without unrelated columns or headers");

        var menu = grid.ContextMenuStrip;
        var copy = menu?.Items.Find("CopySelection", false).FirstOrDefault() as ToolStripMenuItem;
        if (copy is not null)
        {
            grid[4, 1].Selected = true;
            // Verify the generated clipboard payload without touching the user's clipboard.
            var expected = grid.GetClipboardContent()?.GetText(TextDataFormat.UnicodeText);
            Check(expected is not null && expected.Contains(fullText) && expected.Contains("另一行"),
                "multirow copy must retain both selected values");
            var before = grid.SelectedCells.Count;
            var bounds = grid.GetCellDisplayRectangle(4, 0, true);
            typeof(Control).GetMethod("OnMouseDown", PrivateInstance)!.Invoke(grid,
                [new MouseEventArgs(MouseButtons.Right, 1, bounds.Left + 10, bounds.Top + 10, 0)]);
            Check(grid.SelectedCells.Count == before, "right-click inside a selection must preserve all selected cells");
            UiText.Select("en-US");
            Check(copy.Text == "Copy", "copy menu must use concise English");
            UiText.Select("zh-CN");
            Check(copy.Text == "复制", "copy menu must follow language changes");
        }

        var permissions = Field<DataGridView>(form, "PermissionsGrid");
        permissions.ClearSelection();
        permissions[0, 0].Selected = true;
        Check(permissions[0, 0].Selected, "fixed group labels must also be selectable for copying");
        Check(!Field<bool>(form, "_hasConfigurationDraft"), "selection and copy preparation must not modify configuration");
        CheckMouseTextSelection(form, grid, screenshotDirectory);
        CheckHorizontalScrollPainting(form);
        form.Hide();
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    private static void CheckHorizontalScrollPainting(Form owner)
    {
        var type = typeof(MainForm).Assembly.GetType("DComEasy.App.TextSelectableDataGridView")!;
        using var window = new Form { ClientSize = new Size(480, 180), StartPosition = FormStartPosition.CenterParent, TopMost = true };
        using var grid = (DataGridView)Activator.CreateInstance(type, true)!;
        grid.Dock = DockStyle.Fill;
        grid.ReadOnly = true;
        grid.AllowUserToAddRows = false;
        grid.RowHeadersVisible = false;
        grid.Columns.Add(new DataGridViewTextBoxColumn { Width = 340 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Width = 340 });
        grid.Rows.Add("横向滚动文字 alpha beta gamma", "往返滚动后不应重叠或变粗");
        window.Controls.Add(grid);
        // Fade-in blends the first capture with the desktop, even in areas outside the scrolled row.
        const int DwmwaTransitionsForceDisabled = 3;
        int disable = 1;
        DwmSetWindowAttribute(window.Handle, DwmwaTransitionsForceDisabled, ref disable, sizeof(int));
        window.Show(owner);
        window.Activate();
        Application.DoEvents();
        grid.ClearSelection();
        grid.Refresh();
        var cell = grid[0, 0];
        var bounds = grid.GetCellDisplayRectangle(0, 0, false);
        var clip = new Rectangle(bounds.Right - 3, bounds.Top, 3, bounds.Height);
        using (var bitmap = new Bitmap(grid.Width, grid.Height))
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Magenta);
            var args = new DataGridViewCellPaintingEventArgs(grid, graphics, clip, bounds, 0, 0,
                DataGridViewElementStates.Visible, cell.Value, cell.FormattedValue, "", cell.InheritedStyle,
                grid.AdvancedCellBorderStyle, DataGridViewPaintParts.All);
            type.GetMethod("OnCellPainting", PrivateInstance)!.Invoke(grid, [args]);
            var outsideUnchanged = true;
            for (var y = bounds.Top + 2; y < bounds.Bottom - 2; y++)
                for (var x = bounds.Left + 2; x < clip.Left; x++)
                    if (bitmap.GetPixel(x, y).ToArgb() != Color.Magenta.ToArgb()) outsideUnchanged = false;
            Check(outsideUnchanged, "partial cell repaint must not draw text outside its invalidated strip");
        }
        Application.DoEvents();
        using var initial = Capture();
        grid.HorizontalScrollingOffset = 70;
        Application.DoEvents();
        grid.Update();
        using (var shifted = Capture())
        {
            var shiftedCorrectly = true;
            for (var y = bounds.Top + 4; y < bounds.Bottom - 4; y++)
                for (var x = bounds.Left + 8; x < bounds.Right - 78; x++)
                    if (shifted.GetPixel(x, y) != initial.GetPixel(x + 70, y)) shiftedCorrectly = false;
            Check(shiftedCorrectly, "text pixels must shift with the header during a partial-column scroll");
        }

        foreach (var offset in new[] { 70, 160, 40, 0, 190, 0 })
        {
            grid.HorizontalScrollingOffset = offset;
            Application.DoEvents();
            grid.Update();
        }
        using var returned = Capture();
        var same = true;
        for (var y = bounds.Top + 2; y < bounds.Bottom - 2; y++)
            for (var x = bounds.Left + 2; x < bounds.Right - 2; x++)
                if (initial.GetPixel(x, y) != returned.GetPixel(x, y)) same = false;
        if (!same)
        {
            initial.Save(Path.Combine(Path.GetTempPath(), "DComEasy.scroll-before.png"));
            returned.Save(Path.Combine(Path.GetTempPath(), "DComEasy.scroll-after.png"));
        }
        Check(same, "horizontal scroll round trips must preserve the original text pixels without ghosting");
        window.Close();

        Bitmap Capture()
        {
            // Let the compositor present the frame without forcing a repaint that could hide invalidation bugs.
            Thread.Sleep(250);
            Application.DoEvents();
            var bitmap = new Bitmap(grid.Width, grid.Height);
            if (IsIsolatedDesktop())
                grid.DrawToBitmap(bitmap, new Rectangle(Point.Empty, grid.Size));
            else
            {
                using var graphics = Graphics.FromImage(bitmap);
                graphics.CopyFromScreen(grid.PointToScreen(Point.Empty), Point.Empty, grid.Size);
            }
            return bitmap;
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendDragMessage(IntPtr handle, uint message, IntPtr buttons, IntPtr location);

    private static void CheckMouseTextSelection(MainForm form, DataGridView grid, string? screenshotDirectory)
    {
        form.Size = form.MinimumSize;
        var workArea = Screen.FromControl(form).WorkingArea;
        form.Location = new Point(workArea.Left + Math.Max(0, (workArea.Width - form.Width) / 2),
            workArea.Top + Math.Max(0, (workArea.Height - form.Height) / 2));
        grid.Rows.Clear();
        const string value = "alpha beta gamma";
        grid.Rows.Add("Target", "TCP 135", value, "Pass", "Details");
        grid.ClearSelection();
        form.Activate();
        grid.Focus();
        Application.DoEvents();
        var bounds = grid.GetCellDisplayRectangle(2, 0, true);
        var style = grid[2, 0].InheritedStyle;
        var start = new Point(bounds.Left + style.Padding.Left + 1, bounds.Top + bounds.Height / 2);
        using var graphics = grid.CreateGraphics();
        using var format = (StringFormat)StringFormat.GenericTypographic.Clone();
        var width = graphics.MeasureString("alpha", style.Font!, int.MaxValue, format).Width;
        var end = new Point(start.X + (int)Math.Round(width) - 1, start.Y);
        using var before = new Bitmap(grid.Width, grid.Height);
        grid.DrawToBitmap(before, grid.ClientRectangle);
        typeof(Control).GetMethod("OnMouseDown", PrivateInstance)!.Invoke(grid,
            [new MouseEventArgs(MouseButtons.Left, 1, start.X, start.Y, 0)]);
        Check(!grid.Controls.OfType<TextBoxBase>().Any(control => control.Visible) && !grid.IsCurrentCellInEditMode,
            "clicking text must never display an input control or enter edit mode");
        using var after = new Bitmap(grid.Width, grid.Height);
        grid.DrawToBitmap(after, grid.ClientRectangle);
        var unchanged = true;
        for (var y = bounds.Top + 2; y < bounds.Bottom - 2 && unchanged; y++)
            for (var x = bounds.Left + 2; x < bounds.Right - 2; x++)
                if (before.GetPixel(x, y) != after.GetPixel(x, y)) { unchanged = false; break; }
        Check(unchanged, "clicking text must keep its position, background and appearance unchanged");
        typeof(Control).GetMethod("OnMouseMove", PrivateInstance)!.Invoke(grid,
            [new MouseEventArgs(MouseButtons.Left, 0, end.X, end.Y, 0)]);
        typeof(Control).GetMethod("OnMouseUp", PrivateInstance)!.Invoke(grid,
            [new MouseEventArgs(MouseButtons.Left, 1, end.X, end.Y, 0)]);
        Check(grid.GetClipboardContent()?.GetText(TextDataFormat.UnicodeText) == "alpha",
            "dragging over original text must copy only the selected substring");
        Check(Convert.ToString(grid[2, 0].Value) == value && !Field<bool>(form, "_hasConfigurationDraft"),
            "text selection must leave values and configuration unchanged");
        grid.ContextMenuStrip!.Show(grid, end);
        Application.DoEvents();
        Check(grid.GetClipboardContent()?.GetText(TextDataFormat.UnicodeText) == "alpha",
            "the right-click menu must retain the selected text");
        grid.ContextMenuStrip.Close();

        var isolated = IsIsolatedDesktop();
        var oldCursor = Cursor.Position;
        try
        {
            form.TopMost = true;
            form.BringToFront();
            form.Activate();
            SetForegroundWindow(form.Handle);
            grid.Focus();
            Application.DoEvents();
            // Keep this independent native drag outside the previous UI tests'
            // double-click window and wait for foreground activation to settle.
            Thread.Sleep(SystemInformation.DoubleClickTime + 50);
            Application.DoEvents();
            if (isolated) SendGridMouse(0x0201, start); // WM_LBUTTONDOWN
            else
            {
                var screenStart = grid.PointToScreen(start);
                SetCursorPos(screenStart.X, screenStart.Y);
                MouseEvent(0x0002, 0, 0, 0, UIntPtr.Zero);
            }
            PumpUntil(() => grid.Capture, "native mouse down must begin selection on the grid itself");
            // WinForms reads the physical button state for WM_MOUSEMOVE.
            if (isolated)
                typeof(Control).GetMethod("OnMouseMove", PrivateInstance)!.Invoke(grid,
                    [new MouseEventArgs(MouseButtons.Left, 0, end.X, end.Y, 0)]);
            else
            {
                var target = grid.PointToScreen(end);
                SetCursorPos(target.X, target.Y);
            }
            PumpUntil(() => grid.GetClipboardContent()?.GetText(TextDataFormat.UnicodeText) == "alpha",
                "native mouse dragging must select original text without an input box");
        }
        finally
        {
            if (isolated) SendGridMouse(0x0202, end); // WM_LBUTTONUP
            else MouseEvent(0x0004, 0, 0, 0, UIntPtr.Zero);
            PumpUntil(() => !grid.Capture, "releasing the mouse must finish selection");
            form.TopMost = false;
            if (!isolated) SetCursorPos(oldCursor.X, oldCursor.Y);
        }

        void SendGridMouse(uint message, Point point) =>
            SendDragMessage(grid.Handle, message, message == 0x0202 ? 0 : 1, point.X | (point.Y << 16));
        if (screenshotDirectory is not null)
        {
            Directory.CreateDirectory(screenshotDirectory);
            using var preview = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(preview, form.ClientRectangle);
            preview.Save(Path.Combine(screenshotDirectory, "plain-text-selection.png"));
        }
        grid[2, 0].Value = "第一行中文\r\nSecond line 👋🏽";
        bounds = grid.GetCellDisplayRectangle(2, 0, true);
        typeof(Control).GetMethod("OnMouseDown", PrivateInstance)!.Invoke(grid,
            [new MouseEventArgs(MouseButtons.Left, 1, bounds.Left + 9, bounds.Top + 6, 0)]);
        typeof(Control).GetMethod("OnKeyDown", PrivateInstance)!.Invoke(grid, [new KeyEventArgs(Keys.Control | Keys.A)]);
        Check(grid.GetClipboardContent()?.GetText(TextDataFormat.UnicodeText) == Convert.ToString(grid[2, 0].Value),
            "select all must preserve Chinese, line breaks and combined Unicode characters");
        typeof(Control).GetMethod("OnMouseUp", PrivateInstance)!.Invoke(grid,
            [new MouseEventArgs(MouseButtons.Left, 1, bounds.Left + 9, bounds.Top + 6, 0)]);
        grid.Hide();
        grid.Rows.Clear();
        grid.Show();
        Check(grid.GetClipboardContent() is null, "refreshing a hidden list must clear the previous text selection");
    }
}
