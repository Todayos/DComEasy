using System.Runtime.InteropServices;
using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private void InitializeGridCopy()
    {
        foreach (var text in CopyableControls(this).OfType<TextBoxBase>().Where(text => text.ReadOnly))
            CopyableMessage.Attach(text);
        CopyableMessage.Attach(UserStatusLabel, () => _userStatusMessage?.Invoke() ?? UserStatusLabel.Text);
        foreach (var message in new Control[] { _reportSuccessLabel, ProtocolStatusLabel,
            ConnectionIdentityLabel, _networkNotice }) CopyableMessage.Attach(message);
        var grids = new List<DataGridView> { InspectionGrid, DcomRolePermissionsGrid, EnvironmentRepairGrid, PermissionsGrid, ProtocolsGrid, NetworkGrid, OpcValueGrid, _connectionHistoryGrid };
        foreach (var grid in grids)
        {
            if (grid != _connectionHistoryGrid)
            {
                grid.MultiSelect = true;
                grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            }
            grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
            var menu = grid.ContextMenuStrip ?? new ContextMenuStrip(components!)
            {
                BackColor = UiTheme.SurfaceRaised,
                ForeColor = UiTheme.Text,
                ShowImageMargin = false
            };
            menu.Font = UiTheme.BodyFont();
            if (grid != _connectionHistoryGrid)
            {
                var copy = new ToolStripMenuItem { Name = "CopySelection", ShowShortcutKeys = false };
                UiBindings.Bind(copy, "Text", () => UiText.Get("App.Grid.Copy"));
                copy.Click += (_, _) => CopyGridSelection(grid);
                var selectAll = new ToolStripMenuItem { Name = "SelectAll", ShowShortcutKeys = false };
                UiBindings.Bind(selectAll, "Text", () => UiText.Get("App.Grid.SelectAll"));
                selectAll.Click += (_, _) =>
                {
                    if (grid == OpcValueGrid)
                    {
                        foreach (DataGridViewRow row in grid.Rows) row.Cells["MonitorSelected"].Value = true;
                        return;
                    }
                    if (grid is not TextSelectableDataGridView textGrid || !textGrid.SelectAllText()) grid.SelectAll();
                };
                menu.Items.AddRange([copy, selectAll]);
                ToolStripMenuItem? openServices = null;
                ToolStripSeparator? openServicesSeparator = null;
                if (grid == InspectionGrid)
                {
                    openServices = new ToolStripMenuItem { Name = "OpenWindowsServices", ShowShortcutKeys = false };
                    UiBindings.Bind(openServices, "Text", () => UiText.Get("App.Inspection.OpenWindowsServices"));
                    openServices.Click += (_, _) => OpenWindowsServices();
                    openServicesSeparator = new ToolStripSeparator { Name = "OpenWindowsServicesSeparator" };
                    menu.Items.Add(openServicesSeparator);
                    menu.Items.Add(openServices);
                }
                menu.Opening += (_, _) =>
                {
                    copy.Enabled = grid.SelectedCells.Count > 0;
                    selectAll.Enabled = grid.Rows.Count > 0;
                    if (openServices is not null)
                    {
                        var item = grid.CurrentRow?.Tag as DComEasy.Core.Environment.InspectionItem;
                        openServices.Visible = item?.NameText?.Key == "Backend.Opc.Service";
                        openServicesSeparator!.Visible = openServices.Visible;
                    }
                };
            }
            grid.ContextMenuStrip = menu;
            grid.MouseDown += (_, e) =>
            {
                if (e.Button != MouseButtons.Right) return;
                var hit = grid.HitTest(e.X, e.Y);
                if (hit.RowIndex < 0 || hit.ColumnIndex < 0) return;
                var cell = grid[hit.ColumnIndex, hit.RowIndex];
                if (cell.Selected) return;
                grid.CurrentCell = cell;
                grid.ClearSelection();
                cell.Selected = true;
            };
            grid.KeyDown += (_, e) =>
            {
                if (e.KeyData != (Keys.Control | Keys.C)) return;
                CopyGridSelection(grid);
                e.Handled = true;
                e.SuppressKeyPress = true;
            };
        }
    }

    private void OpenWindowsServices()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("services.msc")
            {
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            SelectableMessageDialog.Show(this, exception.Message, UiText.Get("App.Inspection.OpenWindowsServices"),
                MessageBoxButtons.OK, MessageBoxIcon.Error, guide: GuideTopic.WindowsService);
        }
    }

    private static IEnumerable<Control> CopyableControls(Control parent) => parent.Controls.Cast<Control>()
        .SelectMany(control => new[] { control }.Concat(CopyableControls(control)));

    private void CopyGridSelection(DataGridView grid)
    {
        if (grid.GetClipboardContent() is not { } content) return;
        try { Clipboard.SetDataObject(content, copy: true, retryTimes: 5, retryDelay: 50); }
        catch (ExternalException)
        {
            SelectableMessageDialog.Show(this, UiText.Get("App.Grid.ClipboardBusy"),
                UiText.Get("App.Grid.Copy"), MessageBoxButtons.OK, MessageBoxIcon.Information, guide: GuideTopic.Clipboard);
        }
    }
}
