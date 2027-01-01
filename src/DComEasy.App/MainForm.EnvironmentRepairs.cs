using DComEasy.Core.Configuration;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private Action _fitConfigurationEditor = null!;
    private Label _repairCaption = null!;
    private EnvironmentRepair _pendingTemplateRepairs;

    private IEnumerable<RepairChoice> RepairChoices(bool selected) =>
        EnvironmentRepairGrid.Rows.Cast<DataGridViewRow>()
            .Where(row => row.Tag is RepairChoice && (row.Cells[0].Value is true) == selected)
            .Select(row => (RepairChoice)row.Tag!);

    public EnvironmentRepair SelectedRepairs => _lastInspection is null ? _pendingTemplateRepairs
        : RepairChoices(true).Aggregate(EnvironmentRepair.None, (value, row) => value | row.Kind);

    private void ApplyRepairSelection(EnvironmentRepair selection)
    {
        if (_lastInspection is null) _pendingTemplateRepairs = selection;
        foreach (DataGridViewRow row in EnvironmentRepairGrid.Rows)
            row.Cells[0].Value = selection.HasFlag(((RepairChoice)row.Tag!).Kind);
    }

    private Control BuildEnvironmentRepairs()
    {
        var grid = EnvironmentRepairGrid = new TextSelectableDataGridView
        {
            Name = "EnvironmentRepairGrid", SelectTextOnMouseDown = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, MultiSelect = false,
            Dock = DockStyle.Fill, ScrollBars = ScrollBars.None, Margin = Padding.Empty
        };
        UiTheme.StyleGrid(grid, fullRowSelection: false);
        grid.ColumnHeadersHeight = 32;
        grid.RowTemplate.MinimumHeight = grid.RowTemplate.Height = 36;
        grid.Columns.Add(UiBindings.Bind(new ThemedCheckBoxColumn
        {
            Name = "RepairSelected", AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Width = 96,
            SortMode = DataGridViewColumnSortMode.NotSortable
        }, "HeaderText", () => UiText.Get("App.Configuration.Select")));
        grid.Columns[0].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        grid.Columns[0].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        foreach (var (name, key, weight) in new[] { ("RepairName", "Item", 190), ("RepairState", "State", 148), ("RepairAction", "Action", 100) })
            grid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn
            {
                Name = name, FillWeight = weight, ReadOnly = true, SortMode = DataGridViewColumnSortMode.NotSortable
            }, "HeaderText", () => UiText.Get("App.Configuration." + key)));
        grid.Columns["RepairState"]!.DefaultCellStyle.ForeColor = UiTheme.Amber;
        _repairCaption = SectionCaption(() => UiText.Get("App.Configuration.CheckFirst"));
        grid.Visible = false;
        var section = StepSection(2, AppIcon.Wrench, () => UiText.Get("App.Configuration.RepairTitle"), grid, _repairCaption);
        section.Name = "EnvironmentRepairSection";
        section.Padding = new Padding(16, 48, 16, 16);
        section.Margin = new Padding(0, 0, 0, 8);
        return section;
    }

    private void ShowRepairOptions(MachineInspectionSnapshot snapshot, EnvironmentRepair selected)
    {
        var grid = EnvironmentRepairGrid;
        grid.Rows.Clear();
        foreach (var choice in RepairChoice.ForInspection(snapshot, UiText.Culture))
        {
            var index = grid.Rows.Add(selected.HasFlag(choice.Kind), choice.ShortName, choice.State, choice.Action);
            grid.Rows[index].Tag = choice;
            grid.Rows[index].Cells["RepairName"].ToolTipText = choice.Tooltip;
            grid.Rows[index].Cells["RepairAction"].ToolTipText = choice.Action;
        }
        grid.ClearSelection();
        grid.CurrentCell = null;
        grid.Visible = grid.RowCount > 0;
        _repairCaption.ForeColor = grid.RowCount == 0 ? UiTheme.MutedText : UiTheme.Amber;
        _repairCaption.Text = grid.RowCount > 0 ? UiText.Get("App.Configuration.CanRepair", grid.RowCount)
            : UiText.Get("App.Configuration.NothingToRepair");
        _fitConfigurationEditor();
    }
}
