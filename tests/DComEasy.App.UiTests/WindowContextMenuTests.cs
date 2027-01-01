using DComEasy.App;

internal static partial class Program
{
    private static void CheckWindowContextMenu()
    {
        using var form = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector());
        form.Show();
        var sidebar = Field<Button>(form, "InspectionNavigationButton").Parent!;
        var menu = Field<NotifyIcon>(form, "_trayIcon").ContextMenuStrip!;
        Check(form.ContextMenuStrip is null && sidebar.ContextMenuStrip is null,
            "window actions must not be inherited by the form or sidebar children");
        var blank = Enumerable.Range(0, sidebar.Height).Select(y => new Point(sidebar.Width / 2, y))
            .First(point => sidebar.GetChildAtPoint(point) is null);
        RightClick(sidebar, blank);
        Check(menu.Visible && menu.SourceControl == sidebar, "right-clicking bare sidebar space must open window actions");
        menu.Close();
        RightClick(form, new Point(form.Width - 30, form.Height - 50));
        RightClick(Field<Button>(form, "InspectionNavigationButton"), new Point(5, 5));
        RightClick(Field<TabControl>(form, "MainTabs"), new Point(10, 10));
        Check(!menu.Visible, "window actions must not open on content, navigation buttons or form space");
        Check(Field<TreeView>(form, "OpcNodesTree").ContextMenuStrip != menu
            && Field<DataGridView>(form, "_connectionHistoryGrid").ContextMenuStrip != menu
            && Field<DataGridView>(form, "OpcValueGrid").ContextMenuStrip != menu,
            "node, monitoring and history menus must remain independent");

        static void RightClick(Control control, Point point) => typeof(Control).GetMethod("OnMouseUp", PrivateInstance,
            null, [typeof(MouseEventArgs)], null)!.Invoke(control, [new MouseEventArgs(MouseButtons.Right, 1, point.X, point.Y, 0)]);
    }
}
