using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Core.Configuration;
using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private static void SetInspectionTips(DataGridViewCellCollection cells, OpcDisplay? display)
    {
        if (display is null) return;
        cells["InspectionName"].ToolTipText = UiText.Render(display.Tooltip) + "\n" + UiText.Get("Backend.Display.OpenDetail");
    }

    private readonly LanguagePreference _languagePreference;
    private LanguageSelector LanguageSelectorControl = null!;
    private bool _refreshingLanguage;
    private Action? _probeRender;
    private readonly List<StableGridColumns> _gridColumns = [];

    private void RenderProbeError(DComEasy.Core.Common.OperationError error)
    {
        UiBindings.Forget(ConnectionLogTextBox, "Text");
        var text = UiText.Get("App.MainForm.StageCode", UiText.Render(error.MessageText, error.Message), error.Stage, error.Code);
        var guide = GuideTopics.Error(error.Stage, error.Code);
        text += ReportSection("App.Connection.Recommendations", error.Suggestion is not null
            ? UiText.Render(error.SuggestionText, error.Suggestion) : GuideTopics.NextStep(guide));
        ShowConnectionDetails(UiText.Get("App.MainForm.ConnectionTestIncomplete") + text, false, guide);
    }

    private Control BuildLanguageSelector()
    {
        var panel = new Panel { Dock = DockStyle.Bottom, Height = 60, Padding = new Padding(16, 16, 16, 8), BackColor = UiTheme.Sidebar };
        panel.Paint += (_, e) =>
        {
            var inset = 24 * panel.DeviceDpi / 96;
            using var pen = new Pen(UiTheme.GridLine);
            e.Graphics.DrawLine(pen, inset, 0, panel.Width - inset, 0);
        };
        LanguageSelectorControl = new LanguageSelector(LanguageCatalog.All, UiText.Culture.Name)
        {
            Name = "LanguageSelector",
            Dock = DockStyle.Fill
        };
        UiBindings.Bind(LanguageSelectorControl, "AccessibleName", () => UiText.Get("Language.Select"));
        panel.Controls.Add(LanguageSelectorControl);
        return panel;
    }

    private void InitializeLanguageSwitching()
    {
        FitLocalizedGrids();
        _gridColumns.Add(new StableGridColumns(InspectionGrid, "InspectionCategory", "InspectionStatus"));
        _gridColumns.Add(new StableGridColumns(DcomRolePermissionsGrid, "RoleArea", "RoleScope", "RoleStatus"));
        _gridColumns.Add(new StableGridColumns(PermissionsGrid, "PermissionArea", "PermissionScope", "PermissionStatus"));
        _gridColumns.Add(new StableGridColumns(ProtocolsGrid, "ProtocolSelected", "ProtocolCurrent"));
        var networkColumns = new StableGridColumns(NetworkGrid, "NetworkScope", "NetworkStatus")
        {
            ExtraFixedWidthSource = ("NetworkScope", "NetworkDetail", 90)
        };
        _gridColumns.Add(networkColumns);
        networkColumns.Arrange();
        LanguageSelectorControl.LanguageSelected += selected =>
        {
            if (_refreshingLanguage) return;
            _refreshingLanguage = true;
            var applying = _applyingInspection;
            var updating = _updatingProtocols;
            _applyingInspection = true;
            _updatingProtocols = true;
            SuspendLayout();
            try
            {
                UiText.Select(selected.Code);
                RefreshLanguageData();
            }
            finally
            {
                ResumeLayout(true);
                _applyingInspection = applying;
                _updatingProtocols = updating;
                _refreshingLanguage = false;
            }
            try { _languagePreference.Save(selected.Code); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                SelectableMessageDialog.Show(this, UiText.Get("Language.SaveFailed", exception.Message),
                    UiText.Get("Language.Select"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        };
    }

    private void RefreshLanguageData()
    {
        var selected = AuthenticationLevelComboBox.SelectedIndex;
        AuthenticationLevelComboBox.BeginUpdate();
        try
        {
            AuthenticationLevelComboBox.Items.Clear();
            AuthenticationLevelComboBox.Items.AddRange(Enum.GetValues<DcomAuthenticationLevelChoice>()
                .Where(value => value != DcomAuthenticationLevelChoice.KeepCurrent)
                .Select(value => (object)UiText.Render(DcomAuthenticationLevels.ChoiceMessage(value))).ToArray());
            AuthenticationLevelComboBox.SelectedIndex = selected;
        }
        finally { AuthenticationLevelComboBox.EndUpdate(); }

        if (_lastInspection is { } snapshot)
        {
            // The grid excludes reference-only items and may be sorted.
            foreach (DataGridViewRow row in InspectionGrid.Rows)
            {
                if (row.Tag is not InspectionItem item) continue;
                var cells = row.Cells;
                var display = OpcDisplay.For(item);
                SetInspectionTips(cells, display);
                if (item.CategoryId == "Backend.OpcSecurity.Category")
                    foreach (DataGridViewCell cell in cells)
                        cell.ToolTipText = UiText.Get("App.Inspection.EvidenceDetailHint");
                cells["InspectionCategory"].Value = UiText.Render(display?.Category ?? item.CategoryText, item.Category);
                cells["InspectionName"].Value = UiText.Render(display?.Name ?? item.NameText, item.Name);
                cells["InspectionRequired"].Value = UiText.Render(item.RequiredValueText, item.RequiredValue);
                cells["InspectionValue"].Value = UiText.Render(item.ValueText, item.Value);
                cells["InspectionStatus"].Value = StatusText(item.Status);
                cells["InspectionDetail"].Value = UiText.Render(item.DetailText, item.Detail);
                GuideTopics.Inspection(cells["InspectionDetail"], item);
            }
            ShowDcomRolePermissions(snapshot.DcomRolePermissions);
            ShowRepairOptions(snapshot, SelectedRepairs);
            var authentication = snapshot.Items.FirstOrDefault(item => item.Category == "DCOM"
                && item.NameText?.Key == "Backend.Dcom.Authentication");
            // Fall back to the stable legacy field while accepting older inspection providers.
            authentication ??= snapshot.Items.FirstOrDefault(item => item.Category == "DCOM" && item.Name == "默认身份验证级别");
            UiBindings.Forget(AuthenticationCurrentValueLabel, "Text");
            AuthenticationCurrentValueLabel.Text = authentication is null
                ? UiText.Get("App.MainForm.NotRead") : UiText.Render(authentication.ValueText, authentication.Value);
        }

        foreach (DataGridViewRow row in PermissionsGrid.Rows)
        {
            var definition = (DcomPermissionGridRowDefinition)row.Tag!;
            row.Cells["PermissionArea"].Value = PermissionAreaText(definition.Area);
            row.Cells["PermissionScope"].Value = PermissionScopeText(definition.Scope);
            var state = _lastInspection?.DcomConfigurationPermissions.FirstOrDefault(item => item.Area == definition.Area
                && item.Scope == definition.Scope && item.Sid.Value == definition.PrincipalKey);
            row.Cells["PermissionStatus"].Value = state is null
                ? UiText.Get("App.MainForm.NotChecked") : ConfigurationPermissionStatusText(state);
            foreach (var column in DcomPermissionGridLayout.ApplicableColumns(definition.Area)) StyleEditablePermissionCell(row.Cells[column]);
        }
        foreach (DataGridViewRow row in ProtocolsGrid.Rows)
        {
            var code = Convert.ToString(row.Cells["ProtocolCode"].Value)!;
            row.Cells["ProtocolName"].Value = UiText.Render(DcomProtocols.DisplayMessage(code));
            row.Cells["ProtocolDescription"].Value = UiText.Get("App.Protocol.CommunicationDescription");
            row.Cells["ProtocolCurrent"].Value = ProtocolCurrentText(code);
        }
        _inspectionSummary.RefreshLocalizedText();
        RenderConfigurationSummary();
        _inspectionChromeRender?.Invoke();
        if (_inspectionChromeRender is null)
        {
            _inspectionDetailNameLabel.Text = UiText.Get("App.Inspection.PendingConclusion");
        }
        _probeRender?.Invoke();
        RenderOpcValue();
        UpdateConnectionIdentity();
        UpdateLogLayout();
        FitLocalizedGrids();
        foreach (var columns in _gridColumns) columns.Arrange();
    }

    private void FitLocalizedGrids()
    {
        // Derive minimum widths from the active text, not from a particular language.
        // Narrow windows retain horizontal scrolling instead of truncating permission headers.
        int Scale(int value) => (int)Math.Ceiling(value * DeviceDpi / 96d);
        foreach (var grid in new[] { InspectionGrid, PermissionsGrid, DcomRolePermissionsGrid, ProtocolsGrid })
        {
            if (grid == PermissionsGrid)
            {
                FitPermissionColumns();
                continue;
            }
            var logicalHeaderHeight = grid == InspectionGrid || grid == ProtocolsGrid ? 32 : 36;
            grid.ColumnHeadersHeight = (int)Math.Ceiling(logicalHeaderHeight * DeviceDpi / 96d);
            int ValueWidth(params string[] values) => values.Max(value =>
                TextRenderer.MeasureText(value, grid.DefaultCellStyle.Font ?? grid.Font).Width) + Scale(22);
            foreach (DataGridViewColumn column in grid.Columns)
            {
                if (!column.Visible) continue;
                var headerWidth = TextRenderer.MeasureText(column.HeaderText,
                    grid.ColumnHeadersDefaultCellStyle.Font ?? grid.Font).Width;
                column.MinimumWidth = Math.Max(column.MinimumWidth,
                    Math.Max(Scale(46), headerWidth + grid.ColumnHeadersDefaultCellStyle.Padding.Horizontal + Scale(8)));
                if (column.Name.EndsWith("Area", StringComparison.Ordinal) || column.Name.EndsWith("Scope", StringComparison.Ordinal))
                {
                    var labels = column.Name.EndsWith("Area", StringComparison.Ordinal)
                        ? (UiText.Get("App.MainForm.AccessPermissions") + " " + UiText.Get("App.MainForm.LaunchAndActivation"))
                            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        : new[] { UiText.Get("App.MainForm.EditLimits"), UiText.Get("App.MainForm.EditDefaults") };
                    column.MinimumWidth = Math.Max(column.MinimumWidth, ValueWidth(labels));
                    column.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
                }
                var contentMinimum = column.Name switch
                {
                    "InspectionCategory" => Math.Max(Scale(72), ValueWidth("OPCEnum", "OPC DLL")),
                    "InspectionName" => Scale(130),
                    "InspectionRequired" => Scale(140),
                    "InspectionValue" => Scale(160),
                    "InspectionDetail" => Scale(160),
                    "InspectionStatus" => ValueWidth(UiText.Get("App.MainForm.Configured80"),
                        UiText.Get("App.MainForm.NotConfigured83"), UiText.Get("App.MainForm.NeedsAttention"), UiText.Get("App.MainForm.Information")),
                    "Principal" or "RolePrincipal" => ValueWidth("ANONYMOUS LOGON", "Administrators"),
                    "RoleStatus" => ValueWidth(UiText.Get("App.MainForm.Configured"),
                        UiText.Get("App.MainForm.WindowsDefault"), UiText.Get("App.MainForm.NotConfigured")),
                    "PermissionStatus" => ValueWidth(UiText.Get("App.MainForm.NotAdded"),
                        UiText.Get("App.MainForm.WindowsDefault"), UiText.Get("App.MainForm.Saved"), UiText.Get("App.MainForm.InsufficientPermissions"),
                        UiText.Get("App.MainForm.NotChecked"), UiText.Get("App.MainForm.ReadFailed")),
                    "ProtocolCurrent" => ValueWidth(UiText.Get("App.MainForm.Configured"), UiText.Get("App.MainForm.Available")),
                    _ => 0
                };
                column.MinimumWidth = Math.Max(column.MinimumWidth, contentMinimum);
            }
        }
    }

    private void FitPermissionColumns()
    {
        var grid = PermissionsGrid;
        if (grid.ClientSize.Width <= 0) return;
        int Scale(int value) => (int)Math.Ceiling(value * grid.DeviceDpi / 96d);
        int ValueWidth(params string[] values) => values.Max(value =>
            TextRenderer.MeasureText(value, grid.DefaultCellStyle.Font ?? grid.Font).Width) + Scale(22);
        var columns = grid.Columns.Cast<DataGridViewColumn>().Where(column => column.Visible).ToArray();
        foreach (var column in columns)
        {
            var style = column.HeaderCell.InheritedStyle;
            var words = column.HeaderText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var headerMinimum = words.Select(word => TextRenderer.MeasureText(word,
                style.Font ?? grid.Font).Width).DefaultIfEmpty(0).Max() + style.Padding.Horizontal + Scale(10);
            var minimum = column.Name switch
            {
                "PermissionArea" => Scale(86),
                "PermissionScope" => Scale(72),
                "Principal" => ValueWidth("ANONYMOUS LOGON", "Administrators"),
                "PermissionStatus" => ValueWidth(UiText.Get("App.MainForm.NotAdded"),
                    UiText.Get("App.MainForm.WindowsDefault"), UiText.Get("App.MainForm.Saved"),
                    UiText.Get("App.MainForm.InsufficientPermissions"), UiText.Get("App.MainForm.NotChecked"),
                    UiText.Get("App.MainForm.ReadFailed")),
                _ => Scale(72)
            };
            column.HeaderCell.Style.WrapMode = DataGridViewTriState.True;
            // Recompute, rather than retaining larger minimums from a previous language.
            column.MinimumWidth = Math.Max(minimum, headerMinimum);
            column.FillWeight = column.MinimumWidth;
            if (column.Name is "PermissionArea" or "PermissionScope")
                column.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        }
        grid.ScrollBars = columns.Sum(column => column.MinimumWidth) > grid.ClientSize.Width - Scale(2)
            ? ScrollBars.Horizontal : ScrollBars.None;
        var headerHeight = columns.Select(column =>
        {
            var style = column.HeaderCell.InheritedStyle;
            return TextRenderer.MeasureText(column.HeaderText, style.Font ?? grid.Font,
                new Size(Math.Max(1, column.MinimumWidth - style.Padding.Horizontal - Scale(6)), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + style.Padding.Vertical + Scale(6);
        }).DefaultIfEmpty(0).Max();
        grid.ColumnHeadersHeight = Math.Max(Scale(36), headerHeight);
    }

    public void ShowLocalizedUserStatus(Func<string> message, bool canCreate, bool isSuccess, bool neutral = false,
        string? errorStage = null, Func<string>? details = null)
    {
        _userStatusMessage = details ?? message;
        _userCreationAvailable = canCreate;
        UiBindings.Bind(UserStatusLabel, "Text", message);
        _userGuide.SetTopic(neutral || isSuccess ? null : canCreate ? GuideTopic.MissingUser
            : errorStage is null ? GuideTopic.User : GuideTopics.Error(errorStage));
        UserStatusLabel.ForeColor = isSuccess ? UiTheme.Success : canCreate ? UiTheme.Amber : neutral ? UiTheme.MutedText : UiTheme.Red;
        UpdateUserStatusVisual(canCreate, isSuccess, neutral);
    }
}
