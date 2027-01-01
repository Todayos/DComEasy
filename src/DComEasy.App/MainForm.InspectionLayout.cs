using DComEasy.Core.Environment;
using DComEasy.Core.Dcom;
using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private InspectionSummaryStrip _inspectionSummary = null!;
    private Label _inspectionDetailNameLabel = null!;
    private Label _inspectionDetailStatusLabel = null!;
    private Label _inspectionDetailValueLabel = null!;
    private Label _inspectionDetailRequiredLabel = null!;
    private Label _inspectionDetailCategoryLabel = null!;
    private Label _inspectionDetailTextLabel = null!;
    private Label _inspectionDetailAdviceLabel = null!;
    private AppIconControl _inspectionConclusionIcon = null!;
    private Action? _inspectionChromeRender;
    private Control _inspectionSidebarOverview = null!;
    private InspectionHelpPanel _inspectionHelpPanel = null!;

    private static Control BuildConfigurationHeader(Func<string> caption, Button secondary, Button primary, Control? status = null)
    {
        var header = new TableLayoutPanel
        {
            BackColor = UiTheme.Window,
            ColumnCount = 3,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = new Padding(0, 20, 0, 8),
            RowCount = 1
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        var title = UiBindings.Bind(new Label
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            Font = UiTheme.CreateFont(19F, FontStyle.Bold, GraphicsUnit.Point),
            ForeColor = UiTheme.Text,
            TextAlign = ContentAlignment.MiddleLeft
        }, nameof(Label.Text), caption);
        header.Controls.Add(title, 0, 0);
        if (status is not null) header.Controls.Add(status, 1, 0);

        foreach (var button in new[] { secondary, primary })
        {
            button.AutoSize = false;
            button.MinimumSize = button.Size = new Size(ConfigurationPageLayout.ActionWidth, 36);
            button.Margin = button == secondary ? new Padding(0, 0, ConfigurationPageLayout.ActionGap, 0) : Padding.Empty;
        }
        var actions = ActionRow(secondary, primary);
        actions.Name = status is null ? "ConfigurationHeaderActions" : "InspectionHeaderActions";
        actions.Dock = DockStyle.None;
        actions.Anchor = AnchorStyles.Right;
        header.Controls.Add(actions, 2, 0);
        return header;
    }

    private Control BuildModernInspectionPage()
    {
        var header = BuildConfigurationHeader(() => UiText.Get("App.MainForm_Designer.ConfigurationCheck"),
            ExportReportButton, CheckButton, CreateReportStatus());

        _inspectionSummary = new InspectionSummaryStrip
        {
            BackColor = UiTheme.Surface,
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Text,
            Margin = Padding.Empty,
            AccessibleRole = AccessibleRole.StatusBar
        };
        var summary = new ThemedPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 16),
            Padding = new Padding(6)
        };
        summary.Controls.Add(_inspectionSummary);

        InspectionGrid = new TextSelectableDataGridView
        {
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None,
            Dock = DockStyle.Fill,
            MultiSelect = false,
            Name = "InspectionGrid",
            ReadOnly = true
        };
        UiTheme.StyleGrid(InspectionGrid, fullRowSelection: true);
        InspectionGrid.ColumnHeadersHeight = 30;
        InspectionGrid.RowTemplate.MinimumHeight = 24;
        InspectionGrid.RowTemplate.Height = 24;
        InspectionGrid.DefaultCellStyle.Padding = new Padding(8, 2, 4, 2);
        InspectionGrid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
        InspectionGrid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn
        {
            Name = "InspectionCategory", HeaderText = UiText.Get("App.MainForm_Designer.Category"),
            FillWeight = 74, MinimumWidth = 92, Visible = false
        }, "HeaderText", () => UiText.Get("App.MainForm_Designer.Category")));
        InspectionGrid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn
        {
            Name = "InspectionName", HeaderText = UiText.Get("App.MainForm_Designer.Setting"),
            FillWeight = 175, MinimumWidth = 150
        }, "HeaderText", () => UiText.Get("App.MainForm_Designer.Setting")));
        InspectionGrid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn
        {
            Name = "InspectionValue", HeaderText = UiText.Get("App.MainForm_Designer.CurrentValue"),
            FillWeight = 210, MinimumWidth = 170
        }, "HeaderText", () => UiText.Get("App.MainForm_Designer.CurrentValue")));
        InspectionGrid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn
        {
            Name = "InspectionRequired", HeaderText = UiText.Get("App.MainForm_Designer.RequiredValue"),
            FillWeight = 135, MinimumWidth = 170, Visible = true
        }, "HeaderText", () => UiText.Get("App.MainForm_Designer.RequiredValue")));
        InspectionGrid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn
        {
            Name = "InspectionStatus", HeaderText = UiText.Get("App.MainForm_Designer.Status"),
            FillWeight = 75, MinimumWidth = 92
        }, "HeaderText", () => UiText.Get("App.MainForm_Designer.Status")));
        InspectionGrid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn
        {
            Name = "InspectionDetail", HeaderText = UiText.Get("App.MainForm_Designer.ReasonSuggestedAction"),
            FillWeight = 125, MinimumWidth = 160, Visible = true
        }, "HeaderText", () => UiText.Get("App.MainForm_Designer.ReasonSuggestedAction")));
        ConfigureNonSortableColumns(InspectionGrid);
        InspectionGrid.SelectionChanged += (_, _) => RenderSelectedInspectionDetail();
        InspectionGrid.CellDoubleClick += (_, e) => OpenInspectionEvidenceDetail(e.RowIndex);
        InspectionGrid.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { OpenInspectionEvidenceDetail(InspectionGrid.CurrentRow?.Index ?? -1); e.Handled = true; e.SuppressKeyPress = true; } };

        DcomRolePermissionsGrid = BuildInspectionPermissionsGrid();

        var results = new TableLayoutPanel
        {
            BackColor = UiTheme.Window,
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            RowCount = 1
        };
        results.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        results.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        var inspectionOutline = new Panel
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(1),
            BackColor = UiTheme.GridLine
        };
        inspectionOutline.Controls.Add(SlimDataGridViewHost.Create(InspectionGrid));
        var checks = Section(() => UiText.Get("App.Inspection.BasicOverview"), inspectionOutline);
        _inspectionReferenceLink = UiBindings.Bind(new LinkLabel
        {
            Name = "InspectionReferenceLink", AutoSize = true, Enabled = false,
            Font = UiTheme.BodyFont(), LinkColor = UiTheme.Accent,
            Text = UiText.Get("App.Inspection.ReferenceLink")
        }, nameof(LinkLabel.Text), () => UiText.Get("App.Inspection.ReferenceLink"));
        _inspectionReferenceLink.LinkClicked += (_, _) => OpenInspectionReferences();
        checks.Controls.Add(_inspectionReferenceLink);
        void PositionReferenceLink() => _inspectionReferenceLink.Location =
            new Point(Math.Max(16, checks.ClientSize.Width - _inspectionReferenceLink.Width - 16), 14);
        checks.SizeChanged += (_, _) => PositionReferenceLink();
        _inspectionReferenceLink.TextChanged += (_, _) => PositionReferenceLink();
        PositionReferenceLink();
        _inspectionReferenceLink.BringToFront();
        checks.Margin = Padding.Empty;
        results.Controls.Add(checks, 0, 0);
        var body = new TableLayoutPanel
        {
            BackColor = UiTheme.Window,
            ColumnCount = 2,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            RowCount = 1
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, ConfigurationPageLayout.SidebarWidth));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        var permissions = BuildInspectionPermissionsSection(SlimDataGridViewHost.Create(DcomRolePermissionsGrid));
        var left = new TableLayoutPanel
        {
            BackColor = UiTheme.Window, ColumnCount = 1, RowCount = 3,
            Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0), Padding = Padding.Empty
        };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 96F));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 100F));
        results.Margin = Padding.Empty;
        left.Controls.Add(summary, 0, 0);
        left.Controls.Add(StackTables("InspectionSplitter", results, permissions,
            minUpper: 118, minLower: 152, defaultHeight: _ => InspectionGrid.RowCount == 0
                ? 146 : GridSectionHeight(InspectionGrid, 64),
            content: InspectionGrid), 0, 1);
        var legend = BuildInspectionExplanation();
        left.Controls.Add(legend, 0, 2);
        left.SizeChanged += (_, _) =>
        {
            var compact = left.Height < left.LogicalToDeviceUnits(690);
            left.RowStyles[0].Height = left.LogicalToDeviceUnits(compact ? 80 : 96);
            left.RowStyles[2].Height = left.LogicalToDeviceUnits(compact ? 76 : 100);
            summary.Margin = new Padding(0, 0, 0, left.LogicalToDeviceUnits(compact ? 8 : 16));
            legend.Margin = new Padding(0, left.LogicalToDeviceUnits(compact ? 8 : 16), 0, 0);
            legend.Padding = new Padding(legend.LogicalToDeviceUnits(16), legend.LogicalToDeviceUnits(compact ? 6 : 14),
                legend.LogicalToDeviceUnits(16), legend.LogicalToDeviceUnits(compact ? 6 : 14));
        };
        body.Controls.Add(left, 0, 0);
        body.Controls.Add(BuildInspectionDetailPanel(), 1, 0);

        var page = new TableLayoutPanel
        {
            BackColor = UiTheme.Window,
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = new Padding(0, 14, 0, 14),
            RowCount = 2
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, ConfigurationPageLayout.HeaderHeight));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        page.Controls.Add(header, 0, 0);
        page.Controls.Add(body, 0, 1);
        return page;
    }

    private readonly GuideLink _permissionGuide = new("PermissionGuide");

    private ThemedPanel BuildInspectionPermissionsSection(Control grid)
    {
        var section = new ThemedPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(5) };
        var layout = new TableLayoutPanel
        {
            BackColor = UiTheme.Surface, ColumnCount = 1, RowCount = 2,
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(10, 0, 10, 10)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var header = new TableLayoutPanel
        {
            BackColor = UiTheme.Surface, ColumnCount = 3, RowCount = 1,
            Dock = DockStyle.Fill, Margin = Padding.Empty
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var titleIcon = IconControl(AppIcon.Users, UiTheme.Accent, 18);
        titleIcon.Dock = DockStyle.Fill;
        titleIcon.Margin = new Padding(0, 1, 4, 0);
        header.Controls.Add(titleIcon, 0, 0);
        header.Controls.Add(_permissionGuide, 2, 0);
        header.Controls.Add(UiBindings.Bind(new Label
        {
            Dock = DockStyle.Fill, Font = UiTheme.SectionTitleFont(), ForeColor = UiTheme.Text,
            Margin = Padding.Empty, TextAlign = ContentAlignment.MiddleLeft,
            Text = UiText.Get("App.MainForm_Designer.DCOMRolePermissions")
        }, nameof(Label.Text), () => UiText.Get("App.MainForm_Designer.DCOMRolePermissions")), 1, 0);
        grid.Dock = DockStyle.Fill;
        grid.Margin = Padding.Empty;
        layout.Controls.Add(header, 0, 0);
        layout.Controls.Add(grid, 0, 1);
        section.Controls.Add(layout);
        return section;
    }

    private static AppIconControl IconControl(AppIcon icon, Color color, int size = 16)
        => new(icon, color, size) { AutoSize = false };

    private static Control BuildInspectionExplanation()
    {
        var strip = new ThemedPanel
        {
            Name = "InspectionExplanation", Dock = DockStyle.Fill,
            Margin = new Padding(0, 16, 0, 0), Padding = new Padding(16, 14, 16, 14)
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1,
            Margin = Padding.Empty, BackColor = UiTheme.Surface
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        for (var index = 0; index < 4; index++) layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 17F));
        var explanationIcon = IconControl(AppIcon.Information, UiTheme.Accent, 16);
        explanationIcon.Name = "InspectionExplanationIcon";
        explanationIcon.Anchor = AnchorStyles.Top;
        explanationIcon.Margin = new Padding(0, 2, 0, 0);
        explanationIcon.Size = new Size(22, 22);
        layout.Controls.Add(explanationIcon, 0, 0);
        var note = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2,
            Margin = Padding.Empty, BackColor = UiTheme.Surface, Size = Size.Empty
        };
        note.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        note.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        note.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        note.Controls.Add(UiBindings.Bind(new Label
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, Font = UiTheme.BodyFont(strong: true),
            ForeColor = UiTheme.Text, TextAlign = ContentAlignment.MiddleLeft
        }, "Text", () => UiText.Get("App.Inspection.Explanation")), 0, 0);
        note.Controls.Add(UiBindings.Bind(new Label
        {
            Name = "InspectionExplanationBody",
            Dock = DockStyle.Fill, AutoEllipsis = false, BackColor = UiTheme.Surface,
            ForeColor = UiTheme.MutedText, Font = UiTheme.CreateFont(8.5F, FontStyle.Bold),
            Margin = Padding.Empty, Padding = new Padding(0, 1, 0, 0),
            TextAlign = ContentAlignment.TopLeft
        }, "Text", () => UiText.Get("App.Inspection.ExplanationBody")), 0, 1);
        layout.Controls.Add(note, 1, 0);
        var legends = new[]
        {
            ("App.Inspection.LegendConfiguredTitle", "App.Inspection.LegendConfigured", UiTheme.Success, AppIcon.Check),
            ("App.Inspection.LegendReviewTitle", "App.Inspection.LegendReview", UiTheme.Amber, AppIcon.Warning),
            ("App.Inspection.LegendInformationTitle", "App.Inspection.LegendInformation", UiTheme.Accent, AppIcon.Information),
            ("App.Inspection.Unset", "App.Inspection.LegendUnset", UiTheme.MutedText, AppIcon.Unset)
        };
        for (var index = 0; index < legends.Length; index++)
        {
            var legend = legends[index];
            var item = new TableLayoutPanel
            {
                Name = $"InspectionLegend{index + 1}", Dock = DockStyle.Fill,
                ColumnCount = 2, RowCount = 2, Margin = new Padding(4, 0, 0, 0),
                BackColor = UiTheme.Surface, Size = Size.Empty
            };
            item.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 26));
            item.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            item.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            item.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Control icon = IconControl(legend.Item4, legend.Item3, 16);
            icon.Anchor = AnchorStyles.None;
            icon.Size = new Size(22, 22);
            item.Controls.Add(icon, 0, 0);
            item.Controls.Add(UiBindings.Bind(new Label
            {
                Name = $"InspectionLegendTitle{index + 1}",
                Dock = DockStyle.Fill, Font = UiTheme.GridFont(strong: true), ForeColor = UiTheme.Text,
                TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty
            }, "Text", () => UiText.Get(legend.Item1)), 1, 0);
            item.Controls.Add(UiBindings.Bind(new Label
            {
                Name = $"InspectionLegendBody{index + 1}",
                Dock = DockStyle.Fill, Font = UiTheme.CreateFont(8.5F, FontStyle.Bold), ForeColor = UiTheme.FaintText,
                TextAlign = ContentAlignment.TopLeft, AutoEllipsis = false, Margin = Padding.Empty,
                Padding = new Padding(0, 1, 0, 0)
            }, "Text", () => UiText.Get(legend.Item2)), 1, 1);
            layout.Controls.Add(item, index + 2, 0);
        }
        strip.Controls.Add(layout);
        return strip;
    }

    private static MergedCellsDataGridView BuildInspectionPermissionsGrid()
    {
        var grid = new MergedCellsDataGridView
        {
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            Dock = DockStyle.Fill,
            Name = "DcomRolePermissionsGrid",
            ReadOnly = true
        };
        UiTheme.StyleDcomPermissionGrid(grid);
        var area = UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "RoleArea", HeaderText = UiText.Get("App.MainForm_Designer.PermissionType"), FillWeight = 125 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.PermissionType"));
        area.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        area.DefaultCellStyle.Padding = Padding.Empty;
        grid.Columns.Add(area);
        var scope = UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "RoleScope", HeaderText = UiText.Get("App.MainForm_Designer.Settings"), FillWeight = 95 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.Settings"));
        scope.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        grid.Columns.Add(scope);
        var principal = UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "RolePrincipal", HeaderText = UiText.Get("App.MainForm_Designer.UserGroup"), FillWeight = 110 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.UserGroup"));
        principal.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
        grid.Columns.Add(principal);
        grid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "RoleLocalAccess", HeaderText = UiText.Get("App.MainForm_Designer.LocalAccess"), FillWeight = 55 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.LocalAccess")));
        grid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "RoleRemoteAccess", HeaderText = UiText.Get("App.MainForm_Designer.RemoteAccess"), FillWeight = 55 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.RemoteAccess")));
        grid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "RoleLocalLaunch", HeaderText = UiText.Get("App.MainForm_Designer.LocalLaunch"), FillWeight = 55 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.LocalLaunch")));
        grid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "RoleRemoteLaunch", HeaderText = UiText.Get("App.MainForm_Designer.RemoteLaunch"), FillWeight = 55 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.RemoteLaunch")));
        grid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "RoleLocalActivation", HeaderText = UiText.Get("App.MainForm_Designer.LocalActivation"), FillWeight = 55 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.LocalActivation")));
        grid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "RoleRemoteActivation", HeaderText = UiText.Get("App.MainForm_Designer.RemoteActivation"), FillWeight = 55 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.RemoteActivation")));
        grid.Columns.Add(UiBindings.Bind(new DataGridViewTextBoxColumn { Name = "RoleStatus", HeaderText = UiText.Get("App.MainForm_Designer.Status123"), FillWeight = 90 }, "HeaderText", () => UiText.Get("App.MainForm_Designer.Status123")));
        grid.CellPainting += PaintInspectionPermissionState;
        ConfigureNonSortableColumns(grid);
        grid.MergeColumn("RoleArea");
        grid.MergeColumn("RoleScope");
        grid.AddVerticalSeparatorAfter("RoleScope");
        return grid;
    }

    private static void PaintInspectionPermissionState(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (sender is not DataGridView grid
            || e.RowIndex < 0
            || e.ColumnIndex < 0
            || e.Graphics is null
            || !PermissionColumnNames.Contains(grid.Columns[e.ColumnIndex].Name, StringComparer.Ordinal))
        {
            return;
        }

        var value = Convert.ToString(e.FormattedValue);
        var icon = value switch
        {
            "✓" => AppIcon.Check,
            "×" => AppIcon.Warning,
            _ => AppIcon.None
        };
        if (icon == AppIcon.None) return;

        e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
        var color = icon == AppIcon.Check ? UiTheme.Success : UiTheme.Amber;
        var iconSize = Math.Max(14, 16 * grid.DeviceDpi / 96);
        AppIcons.Draw(e.Graphics, icon, e.CellBounds, color, iconSize);
        e.Handled = true;
    }

    private Control BuildInspectionDetailPanel()
    {
        _inspectionDetailNameLabel = DetailValue(strong: true);
        _inspectionDetailStatusLabel = DetailValue();
        _inspectionDetailValueLabel = DetailValue(smooth: true);
        _inspectionDetailRequiredLabel = DetailValue(smooth: true);
        _inspectionDetailCategoryLabel = DetailValue(smooth: true);
        _inspectionDetailTextLabel = DetailValue(smooth: true);
        _inspectionDetailAdviceLabel = DetailValue();
        _inspectionDetailNameLabel.Font = UiTheme.SectionTitleFont();
        _inspectionDetailNameLabel.ForeColor = UiTheme.Accent;
        _inspectionDetailStatusLabel.ForeColor = UiTheme.MutedText;
        UiBindings.BindAction(_inspectionDetailNameLabel, "InspectionPendingConclusion", () =>
        {
            if (_inspectionChromeRender is not null) return;
            _inspectionDetailNameLabel.Text = UiText.Get("App.Inspection.PendingConclusion");
        });

        var conclusion = new TableLayoutPanel
        {
            Name = "InspectionConclusionBanner",
            BackColor = UiTheme.Selection, ColumnCount = 2, RowCount = 2,
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 8, 0, 8)
        };
        conclusion.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        conclusion.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        conclusion.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        conclusion.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        _inspectionConclusionIcon = IconControl(AppIcon.Information, UiTheme.Accent, 24);
        _inspectionConclusionIcon.Name = "InspectionConclusionStatusIcon";
        _inspectionConclusionIcon.Anchor = AnchorStyles.None;
        _inspectionConclusionIcon.Size = new Size(30, 30);
        conclusion.Controls.Add(_inspectionConclusionIcon, 0, 0);
        conclusion.SetRowSpan(conclusion.GetControlFromPosition(0, 0)!, 2);
        conclusion.Controls.Add(_inspectionDetailNameLabel, 1, 0);
        conclusion.Controls.Add(_inspectionDetailStatusLabel, 1, 1);
        _inspectionDetailStatusLabel.Visible = false;
        conclusion.SetRowSpan(_inspectionDetailNameLabel, 2);

        var metrics = new TableLayoutPanel
        {
            Name = "InspectionConclusionMetrics", BackColor = UiTheme.Surface,
            ColumnCount = 3, RowCount = 4, Dock = DockStyle.Fill, Margin = Padding.Empty
        };
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32F));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42F));
        for (var index = 0; index < 4; index++) metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));
        void Metric(int row, string key, Label value, Color color, AppIcon iconType)
        {
            Control icon = IconControl(iconType, color, 16);
            icon.Name = $"InspectionConclusionMetricIcon{row}";
            icon.Anchor = AnchorStyles.None;
            icon.Size = new Size(22, 22);
            metrics.Controls.Add(icon, 0, row);
            metrics.Controls.Add(UiBindings.Bind(new Label
            {
                Dock = DockStyle.Fill, Font = UiTheme.BodyFont(), ForeColor = UiTheme.MutedText,
                Margin = Padding.Empty, Text = UiText.Get(key), TextAlign = ContentAlignment.MiddleLeft
            }, nameof(Label.Text), () => UiText.Get(key)), 1, row);
            value.ForeColor = color;
            value.TextAlign = ContentAlignment.MiddleRight;
            metrics.Controls.Add(value, 2, row);
        }
        Metric(0, "App.Inspection.Healthy", _inspectionDetailValueLabel, UiTheme.Success, AppIcon.Check);
        Metric(1, "App.Inspection.Information", _inspectionDetailRequiredLabel, UiTheme.Accent, AppIcon.Information);
        Metric(2, "App.Inspection.Review", _inspectionDetailCategoryLabel, UiTheme.Amber, AppIcon.Warning);
        Metric(3, "App.Inspection.Required", _inspectionDetailTextLabel, UiTheme.Red, AppIcon.Error);

        var suggestedActions = BuildInspectionSidebarSection(
            "InspectionSuggestedActions", AppIcon.List, "App.Inspection.SuggestedActions",
            "App.Inspection.SuggestedActionsBody", UiTheme.MutedText);
        var quickHelp = BuildInspectionQuickHelpSection();

        var content = new TableLayoutPanel
        {
            BackColor = UiTheme.Surface, ColumnCount = 1, Dock = DockStyle.Fill,
            Margin = Padding.Empty, Padding = Padding.Empty, RowCount = 9
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 128F));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 15F));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 1F));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 214F));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 35F));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 1F));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 138F));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
        content.Controls.Add(conclusion, 0, 0);
        content.Controls.Add(metrics, 0, 1);
        content.Controls.Add(new Panel { BackColor = UiTheme.Border, Dock = DockStyle.Fill }, 0, 3);
        content.Controls.Add(suggestedActions, 0, 4);
        content.Controls.Add(new Panel { BackColor = UiTheme.Border, Dock = DockStyle.Fill }, 0, 6);
        content.Controls.Add(quickHelp, 0, 7);

        // English advice wraps into more lines than Chinese. Allocate its
        // actual paragraph height before distributing the remaining blank space.
        var adviceBody = suggestedActions.Controls.Find("InspectionSuggestedActionsBody", true).Single();
        void FitSuggestedActions()
        {
            var width = Math.Max(40, adviceBody.ClientSize.Width - adviceBody.Padding.Horizontal);
            var paragraphHeight = adviceBody.Controls.Cast<Control>().Sum(paragraph =>
                paragraph.GetPreferredSize(new Size(width, 0)).Height + paragraph.Margin.Vertical);
            var sectionLayout = (TableLayoutPanel)suggestedActions;
            var requiredHeight = sectionLayout.Padding.Vertical + sectionLayout.RowStyles[0].Height
                + adviceBody.Margin.Vertical + paragraphHeight;
            if (Math.Abs(content.RowStyles[4].Height - requiredHeight) > 1)
                content.RowStyles[4].Height = requiredHeight;
        }
        adviceBody.Layout += (_, _) => FitSuggestedActions();
        foreach (Control paragraph in adviceBody.Controls)
            paragraph.TextChanged += (_, _) => FitSuggestedActions();
        FitSuggestedActions();

        var panel = Section(() => UiText.Get("App.Inspection.Conclusion"), content);
        panel.Margin = Padding.Empty;
        panel.Padding = new Padding(16, 52, 16, 16);
        var sectionTitle = panel.Controls.OfType<Label>().First(label => label.Font.Bold);
        sectionTitle.Font = UiTheme.SectionTitleFont();
        sectionTitle.AutoSize = false;
        sectionTitle.Location = new Point(48, 10);
        sectionTitle.Size = new Size(Math.Max(40, panel.ClientSize.Width - 64), 26);
        sectionTitle.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        sectionTitle.TextAlign = ContentAlignment.MiddleLeft;
        var sectionIcon = panel.Controls.OfType<AppIconControl>().First();
        sectionIcon.Icon = AppIcon.Check;
        sectionIcon.IconSize = 18;
        sectionIcon.Location = new Point(16, 10);
        sectionIcon.Size = new Size(24, 26);
        _inspectionSidebarOverview = panel;
        _inspectionHelpPanel = new InspectionHelpPanel(
            ShowInspectionSidebarOverview,
            () => MainTabs.SelectedIndex = 1)
        {
            Visible = false
        };
        var host = new Panel
        {
            Name = "InspectionSidebarHost", BackColor = UiTheme.Window,
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = Padding.Empty
        };
        host.Controls.Add(_inspectionHelpPanel);
        host.Controls.Add(_inspectionSidebarOverview);
        return host;
    }

    private Control BuildInspectionQuickHelpSection()
    {
        var section = new TableLayoutPanel
        {
            Name = "InspectionQuickHelp", BackColor = UiTheme.Surface,
            ColumnCount = 2, RowCount = 2, Dock = DockStyle.Fill,
            Margin = Padding.Empty, Padding = new Padding(0, 12, 0, 8)
        };
        section.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        section.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        section.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var icon = IconControl(AppIcon.Question, UiTheme.Accent, 18);
        icon.Anchor = AnchorStyles.None;
        icon.Size = new Size(22, 22);
        section.Controls.Add(icon, 0, 0);
        section.Controls.Add(DetailValueLabel(() => UiText.Get("App.Inspection.QuickHelp"), strong: true), 1, 0);

        var links = new TableLayoutPanel
        {
            Name = "InspectionQuickHelpBody", BackColor = UiTheme.Surface,
            ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill,
            Margin = new Padding(4, 0, 0, 0), Padding = Padding.Empty
        };
        links.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var index = 0; index < 3; index++)
        {
            links.RowStyles.Add(new RowStyle(SizeType.Percent, 33.333F));
            var topicIndex = index;
            var key = $"App.Inspection.Help.Topic{index + 1}";
            var link = UiBindings.Bind(new LinkLabel
            {
                Name = $"InspectionQuickHelpLink{index + 1}", Dock = DockStyle.Fill,
                ActiveLinkColor = UiTheme.PrimaryPressed, LinkColor = UiTheme.Accent,
                VisitedLinkColor = UiTheme.Accent, LinkBehavior = LinkBehavior.HoverUnderline,
                Font = UiTheme.BodyFont(strong: true), Margin = Padding.Empty,
                TextAlign = ContentAlignment.MiddleLeft, TabStop = true
            }, nameof(LinkLabel.Text), () => UiText.Get(key) + "  ›");
            link.LinkClicked += (_, _) => ShowInspectionHelp(topicIndex);
            links.Controls.Add(link, 0, index);
        }
        section.Controls.Add(links, 0, 1);
        section.SetColumnSpan(links, 2);
        return section;
    }

    private void ShowInspectionHelp(int topicIndex)
    {
        _inspectionHelpPanel.ShowTopic(topicIndex);
        _inspectionSidebarOverview.Visible = false;
        _inspectionHelpPanel.Visible = true;
        _inspectionHelpPanel.BringToFront();
        _inspectionHelpPanel.Focus();
    }

    private void ShowInspectionSidebarOverview()
    {
        _inspectionHelpPanel.Visible = false;
        _inspectionSidebarOverview.Visible = true;
        _inspectionSidebarOverview.BringToFront();
    }

    private static Control BuildInspectionSidebarSection(
        string name, AppIcon iconType, string titleKey, string bodyKey, Color bodyColor)
    {
        var section = new TableLayoutPanel
        {
            Name = name, BackColor = UiTheme.Surface, ColumnCount = 2, RowCount = 2,
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 12, 0, 8)
        };
        section.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32));
        section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        section.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        section.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Control icon = IconControl(iconType, UiTheme.Accent, iconType == AppIcon.Question ? 18 : 16);
        icon.Anchor = AnchorStyles.None;
        icon.Size = new Size(22, 22);
        section.Controls.Add(icon, 0, 0);
        section.Controls.Add(DetailValueLabel(() => UiText.Get(titleKey), strong: true), 1, 0);
        string BodyText() => UiText.Get(bodyKey).Replace("\n", Environment.NewLine, StringComparison.Ordinal);
        Control body = name == "InspectionSuggestedActions"
            ? BuildInspectionActionParagraphs(bodyKey)
            : DetailValueLabel(BodyText);
        body.Name = name + "Body";
        if (body is TextBox textBox) textBox.ForeColor = bodyColor;
        body.Margin = new Padding(4, 0, 0, 0);
        section.Controls.Add(body, 0, 1);
        section.SetColumnSpan(body, 2);
        return section;
    }

    private static Control BuildInspectionActionParagraphs(string bodyKey)
    {
        var body = new FlowLayoutPanel
        {
            AutoScroll = false, BackColor = UiTheme.Surface, Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown, Margin = Padding.Empty,
            Padding = Padding.Empty, WrapContents = false
        };
        var font = UiTheme.BodyFont();
        var paragraphGap = Math.Max(4, TextRenderer.MeasureText("示例", font).Height / 2);
        string Paragraph(int index)
        {
            var lines = UiText.Get(bodyKey).Replace("\r", string.Empty, StringComparison.Ordinal).Split('\n');
            return index < lines.Length ? lines[index] : string.Empty;
        }

        for (var index = 0; index < 3; index++)
        {
            var paragraphIndex = index;
            var paragraph = UiBindings.Bind(new Label
            {
                AutoSize = true, BackColor = UiTheme.Surface, Font = font,
                ForeColor = UiTheme.MutedText,
                Margin = new Padding(0, 0, 0, index == 2 ? 0 : paragraphGap),
                Text = Paragraph(index), TextAlign = ContentAlignment.TopLeft
            }, nameof(Label.Text), () => Paragraph(paragraphIndex));
            body.Controls.Add(paragraph);
        }

        void FitParagraphs()
        {
            var width = Math.Max(40, body.ClientSize.Width - body.Padding.Horizontal);
            foreach (Control paragraph in body.Controls)
                paragraph.MaximumSize = new Size(width, 0);
        }
        body.SizeChanged += (_, _) => FitParagraphs();
        FitParagraphs();
        return body;
    }

    private static Control BuildInspectionGuidance()
    {
        var guidance = new TableLayoutPanel
        {
            BackColor = UiTheme.Surface, ColumnCount = 1, RowCount = 5,
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 10, 0, 0)
        };
        guidance.RowStyles.Add(new RowStyle(SizeType.Absolute, 1F));
        guidance.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
        guidance.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        guidance.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
        guidance.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        guidance.Controls.Add(new Panel { BackColor = UiTheme.Border, Dock = DockStyle.Fill }, 0, 0);
        guidance.Controls.Add(DetailValueLabel(() => UiText.Get("App.Inspection.SuggestedActions"), strong: true), 0, 1);
        guidance.Controls.Add(DetailValueLabel(() => UiText.Get("App.Inspection.SuggestedActionsBody")), 0, 2);
        guidance.Controls.Add(DetailValueLabel(() => UiText.Get("App.Inspection.QuickHelp"), strong: true), 0, 3);
        guidance.Controls.Add(DetailValueLabel(() => UiText.Get("App.Inspection.QuickHelpBody")), 0, 4);
        return guidance;
    }

    private static Control DetailValueLabel(Func<string> text, bool strong = false)
    {
        if (!strong)
        {
            return UiBindings.Bind(new TextBox
            {
                BorderStyle = BorderStyle.None, Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
                BackColor = UiTheme.Surface, Font = UiTheme.BodyFont(), ForeColor = UiTheme.MutedText,
                Margin = Padding.Empty, Text = text(), WordWrap = true
            }, nameof(TextBox.Text), text);
        }
        return UiBindings.Bind(new Label
        {
            AutoEllipsis = false, Dock = DockStyle.Fill, Font = UiTheme.BodyFont(strong: true),
            ForeColor = UiTheme.Text, Margin = Padding.Empty, Padding = new Padding(0, 7, 0, 0),
            Text = text(), TextAlign = ContentAlignment.TopLeft
        }, nameof(Label.Text), text);
    }

    private static Label DetailCaption(Func<string> text) => UiBindings.Bind(new Label
    {
        Dock = DockStyle.Fill,
        Margin = Padding.Empty,
        Font = UiTheme.CreateFont(10F, FontStyle.Bold, GraphicsUnit.Point),
        ForeColor = UiTheme.FaintText,
        Text = text(),
        TextAlign = ContentAlignment.MiddleLeft
    }, nameof(Label.Text), text);

    private static Label DetailValue(bool strong = false, bool smooth = false)
    {
        Label value = smooth ? new SmoothTextLabel() : new Label();
        value.AutoEllipsis = true;
        value.Dock = DockStyle.Fill;
        value.Font = UiTheme.CreateFont(11F, FontStyle.Bold, GraphicsUnit.Point);
        value.ForeColor = UiTheme.Text;
        value.Margin = Padding.Empty;
        value.TextAlign = ContentAlignment.MiddleLeft;
        return value;
    }

    private void RenderInspectionChrome(MachineInspectionSnapshot snapshot, InspectionCounts counts)
    {
        var (configured, information, warnings, failures) = counts;
        _inspectionSummary.SetCounts(snapshot.InspectedAt.ToLocalTime(), configured, warnings, failures, counts.Total);
        _inspectionDetailNameLabel.Text = UiText.Get(counts.ConclusionKey);
        ((TableLayoutPanel)_inspectionDetailNameLabel.Parent!).SetRowSpan(_inspectionDetailNameLabel, 1);
        _inspectionDetailStatusLabel.Visible = true;
        _inspectionDetailStatusLabel.Text = UiText.Get(failures == 0
            ? "App.Inspection.EnvironmentHealthyHint"
            : "App.Inspection.EnvironmentNeedsAttentionHint");
        _inspectionDetailValueLabel.Text = configured.ToString();
        _inspectionDetailRequiredLabel.Text = information.ToString();
        _inspectionDetailCategoryLabel.Text = warnings.ToString();
        _inspectionDetailTextLabel.Text = failures.ToString();
        var color = failures > 0 ? UiTheme.Red : warnings > 0 ? UiTheme.Amber : UiTheme.Success;
        _inspectionDetailNameLabel.ForeColor = color;
        _inspectionConclusionIcon.ForeColor = color;
        _inspectionConclusionIcon.Icon = failures == 0 && warnings == 0 ? AppIcon.Check : AppIcon.Error;
        _inspectionDetailNameLabel.Parent!.BackColor = failures > 0 ? UiTheme.RedDark : warnings > 0 ? UiTheme.AmberSurface : UiTheme.SuccessSurface;
        _inspectionDetailStatusLabel.Parent!.BackColor = _inspectionDetailNameLabel.Parent.BackColor;
    }

    private void RenderSelectedInspectionDetail()
    {
        foreach (DataGridViewRow resultRow in InspectionGrid.Rows)
            resultRow.DefaultCellStyle.BackColor = resultRow == InspectionGrid.CurrentRow
                ? UiTheme.Selection : UiTheme.Surface;
    }

    private static (string Description, string Advice) SplitInspectionDetail(string detail)
    {
        var separator = detail.IndexOf('。');
        var separatorLength = 1;
        if (separator < 0)
        {
            separator = detail.IndexOf(". ", StringComparison.Ordinal);
            separatorLength = 2;
        }
        if (separator < 0 || separator + separatorLength >= detail.Length)
            return (detail, string.Empty);
        return (detail[..(separator + separatorLength)].Trim(), detail[(separator + separatorLength)..].Trim());
    }
}

internal sealed class InspectionSummaryStrip : Control
{
    private const TextFormatFlags SummaryTextFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter
        | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
    private bool _pending = true;
    private int _healthy;
    private int _warning;
    private int _failed;
    private int _total;
    private DateTimeOffset _inspectedAt;

    internal InspectionSummaryStrip()
    {
        DoubleBuffered = true;
        Font = UiTheme.CreateFont(11F, FontStyle.Bold, GraphicsUnit.Point);
    }

    internal void SetCounts(DateTimeOffset inspectedAt, int healthy, int warning, int failed, int total)
    {
        _pending = false;
        _inspectedAt = inspectedAt;
        _healthy = healthy;
        _warning = warning;
        _failed = failed;
        _total = total;
        AccessibleName = UiText.Get("App.Inspection.Summary", healthy, warning, failed, total);
        Invalidate();
    }

    internal void RefreshLocalizedText()
    {
        AccessibleName = _pending
            ? UiText.Get("App.Inspection.SummaryPending")
            : UiText.Get("App.Inspection.Summary", _healthy, _warning, _failed, _total);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        if (_pending)
        {
            TextRenderer.DrawText(e.Graphics, UiText.Get("App.Inspection.SummaryPending"), Font,
                new Rectangle(18, 0, Math.Max(0, Width - 36), Height), UiTheme.MutedText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            return;
        }

        var metrics = MetricBounds(ClientSize);
        DrawTextMetric(e.Graphics, metrics[0], AppIcon.Clock, UiText.Get("App.Report.InspectedAt"), _inspectedAt.ToString("yyyy-MM-dd HH:mm:ss"));
        DrawTextMetric(e.Graphics, metrics[1], AppIcon.Table, UiText.Get("App.Inspection.TotalLabel"), _total.ToString());
        DrawMetric(e.Graphics, metrics[2], UiTheme.Success, AppIcon.Check, UiText.Get("App.MainForm.Configured"), _healthy);
        DrawMetric(e.Graphics, metrics[3], UiTheme.Amber, AppIcon.Warning, UiText.Get("App.Inspection.Review"), _warning);
        DrawMetric(e.Graphics, metrics[4], UiTheme.Red, AppIcon.Error, UiText.Get("App.Inspection.Required"), _failed);
        for (var index = 0; index < metrics.Length - 1; index++) DrawSeparator(e.Graphics, metrics[index].Right);
    }

    private static Rectangle[] MetricBounds(Size size)
    {
        var sidePadding = size.Width < 640 ? 8 : 16;
        var usableWidth = Math.Max(0, size.Width - sidePadding * 2);
        var ratios = new[] { .25F, .16F, .22F, .18F, .19F };
        var bounds = new Rectangle[ratios.Length];
        var left = sidePadding;
        var consumed = 0F;
        for (var index = 0; index < ratios.Length; index++)
        {
            consumed += ratios[index];
            var right = index == ratios.Length - 1
                ? size.Width - sidePadding
                : sidePadding + (int)Math.Round(usableWidth * consumed);
            bounds[index] = new Rectangle(left, 0, Math.Max(0, right - left), size.Height);
            left = right;
        }
        return bounds;
    }

    private void DrawTextMetric(Graphics graphics, Rectangle bounds, AppIcon icon, string label, string value)
    {
        var textLeft = DrawMetricIcon(graphics, bounds, icon, UiTheme.Accent);
        using var labelFont = UiTheme.GridFont();
        var rows = TextRows(graphics, bounds, textLeft, labelFont);
        if (icon == AppIcon.Clock && graphics.MeasureString(value, Font).Width > rows.Value.Width)
        {
            using var compact = UiTheme.GridFont(strong: true);
            var lineHeight = compact.Height;
            var top = bounds.Top + (bounds.Height - labelFont.Height - lineHeight * 2) / 2;
            TextRenderer.DrawText(graphics, label, labelFont,
                new Rectangle(rows.Label.X, top, rows.Label.Width, labelFont.Height), UiTheme.FaintText, SummaryTextFlags);
            TextRenderer.DrawText(graphics, value.Replace(" ", Environment.NewLine), compact,
                new Rectangle(rows.Value.X, top + labelFont.Height, rows.Value.Width, lineHeight * 2),
                UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.NoPadding);
            return;
        }
        TextRenderer.DrawText(graphics, label, labelFont, rows.Label, UiTheme.FaintText, SummaryTextFlags);
        DrawSummaryValue(graphics, value, rows.Value, UiTheme.Text);
    }

    private static int DrawMetricIcon(Graphics graphics, Rectangle bounds, AppIcon icon, Color color)
    {
        var size = Math.Min(38, Math.Min(bounds.Height - 4, bounds.Width / 3));
        if (size <= 0) return bounds.Left;
        var box = new Rectangle(bounds.X + 2, bounds.Top + (bounds.Height - size) / 2, size, size);
        using var tint = new SolidBrush(Color.FromArgb(22, color));
        graphics.FillEllipse(tint, box);
        AppIcons.Draw(graphics, icon, box, color, Math.Min(24, size));
        return box.Right + 5;
    }

    private void DrawMetric(Graphics graphics, Rectangle bounds, Color color, AppIcon icon, string label, int count)
    {
        var textLeft = DrawMetricIcon(graphics, bounds, icon, color);
        using var labelFont = UiTheme.GridFont();
        var rows = TextRows(graphics, bounds, textLeft, labelFont);
        TextRenderer.DrawText(graphics, label, labelFont, rows.Label, UiTheme.FaintText, SummaryTextFlags);
        DrawSummaryValue(graphics, count.ToString(), rows.Value,
            color == UiTheme.Red ? UiTheme.Red : UiTheme.Text);
    }

    private void DrawSummaryValue(Graphics graphics, string value, Rectangle bounds, Color color)
    {
        // Render the original font outlines without GDI's small-size grid
        // fitting, which visually flattens the tops of these bold numerals.
        var state = graphics.Save();
        try
        {
            graphics.SetClip(bounds, System.Drawing.Drawing2D.CombineMode.Intersect);
            graphics.TextRenderingHint = UiTheme.TextRendering;
            using var brush = new SolidBrush(color);
            using var format = new StringFormat(StringFormat.GenericTypographic)
            {
                FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip,
                Trimming = StringTrimming.EllipsisCharacter
            };
            var lineHeight = Font.GetHeight(graphics);
            var top = bounds.Top + (float)Math.Floor(Math.Max(0, (bounds.Height - lineHeight) / 2));
            // Keep the bottom safety margin in the text layout rectangle too;
            // do not reduce it back to exactly one font line.
            graphics.DrawString(value, Font, brush,
                new RectangleF(bounds.Left, top, bounds.Width, bounds.Bottom - top), format);
        }
        finally { graphics.Restore(state); }
    }

    private (Rectangle Label, Rectangle Value) TextRows(Graphics graphics, Rectangle bounds, int textLeft, Font labelFont)
    {
        int Scale(int value) => (int)Math.Ceiling(value * DeviceDpi / 96d);
        var edgePadding = Scale(6);
        // Font metrics include ascent/descent and must not be squeezed into
        // fixed pixel rows: larger fonts otherwise lose the tops of digits.
        var labelHeight = (int)Math.Ceiling(labelFont.GetHeight(graphics)) + Scale(2);
        var valueHeight = (int)Math.Ceiling(Font.GetHeight(graphics)) + Scale(4);
        var gap = Scale(2);
        var contentHeight = labelHeight + gap + valueHeight;
        var top = bounds.Y + Math.Max(edgePadding, (bounds.Height - contentHeight) / 2);
        var width = Math.Max(0, bounds.Right - textLeft - edgePadding);
        var label = new Rectangle(textLeft, top, width, labelHeight);
        var valueTop = label.Bottom + gap;
        var value = new Rectangle(textLeft, valueTop, width, valueHeight);
        return (label, value);
    }

    private void DrawSeparator(Graphics graphics, int x)
    {
        using var pen = new Pen(UiTheme.Border);
        graphics.DrawLine(pen, x, 15, x, Math.Max(15, Height - 15));
    }
}
