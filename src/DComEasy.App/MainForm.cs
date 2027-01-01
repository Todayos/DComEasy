using DComEasy.Core.Localization;
using DComEasy.Core.Common;
using DComEasy.Core.Configuration;
using DComEasy.Core.Connections;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Core.Users;

namespace DComEasy.App;

public partial class MainForm : Form, IMainView
{
    private readonly MainFormPresenter _presenter;
    private CancellationTokenSource? _operationCancellation;
    private bool _inspectionCompleted;
    private bool _connectionOperation;
    private bool _connectionCancelRequested;
    private ConnectionProbeResult? _connectionProbe;
    private bool _userCreationAvailable;
    private bool _isBusy;
    private bool _updatingProtocols;
    private bool _updatingDiscoveredServer;
    private bool _clsidFromDiscovery;
    private bool _startingDiscovery;
    private readonly ConfigurationTemplateWorkflow _configurationTemplateWorkflow;

    public MainForm(
        IConfigurationCoordinator coordinator,
        IConnectionProbeLauncher probeLauncher,
        IMachineInspector machineInspector,
        IOpcCredentialStore? credentialStore = null,
        IRestartRequirementStore? restartStore = null,
        string? connectionLogPreferencePath = null,
        string? languagePreferencePath = null,
        System.Globalization.CultureInfo? initialUiCulture = null,
        DComEasy.Core.Network.INetworkToolsService? networkTools = null,
        string? connectionHistoryDirectory = null,
        Func<OperationResult<DcomBasicConfigurationSnapshot>>? readBasicConfiguration = null,
        IOpcServerDiscoveryLauncher? discoveryLauncher = null,
        IConfigurationTemplatePackageService? templatePackageService = null,
        IConfigurationTemplateFileStore? templateFileStore = null,
        DComEasy.App.Monitoring.MonitoringApplicationServices? monitoringServices = null,
        ILocalUserDeletion? userDeletion = null)
    {
        _monitoringServices = monitoringServices;
        _networkTools = networkTools;
        _connectionHistoryStore = new ConnectionHistoryStore(connectionHistoryDirectory);
        _languagePreference = new LanguagePreference(languagePreferencePath);
        UiText.Select(LanguageCatalog.Resolve(_languagePreference.Read(),
            initialUiCulture ?? System.Globalization.CultureInfo.CurrentUICulture));
        _connectionLogPreference = new ConnectionLogPreference(connectionLogPreferencePath);
        _connectionLogHeight = _connectionLogPreference.Read();
        _configurationTemplateWorkflow = new ConfigurationTemplateWorkflow(
            templatePackageService ?? new ConfigurationTemplatePackageService(),
            templateFileStore ?? new ConfigurationTemplateFileStore());
        InitializeComponent();
        using (var iconStream = typeof(MainForm).Assembly.GetManifestResourceStream("DComEasy.App.AppIcon.ico")!)
        using (var sourceIcon = new Icon(iconStream, 32, 32))
        {
            _applicationIcon = (Icon)sourceIcon.Clone();
            Icon = _applicationIcon;
        }
        NativeWindowTheme.ApplyTitleBar(this);
        NativeWindowTheme.ApplyControls(this);
        AddPermissionRows();
        PermissionsGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (PermissionsGrid.IsCurrentCellDirty)
            {
                PermissionsGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        PermissionsGrid.CellValueChanged += (_, eventArgs) =>
        {
            if (eventArgs.RowIndex < 0 || eventArgs.ColumnIndex < 0)
            {
                return;
            }

            var cell = PermissionsGrid.Rows[eventArgs.RowIndex].Cells[eventArgs.ColumnIndex];
            if (cell is DataGridViewCheckBoxCell)
            {
                StyleEditablePermissionCell(cell);
            }
        };
        PermissionsGrid.ColumnHeaderMouseClick += (_, eventArgs) =>
        {
            if (eventArgs.Button == MouseButtons.Left)
            {
                TogglePermissionColumn(eventArgs.ColumnIndex);
            }
        };
        ProtocolsGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (ProtocolsGrid.IsCurrentCellDirty)
            {
                ProtocolsGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        ProtocolsGrid.CellValueChanged += (_, eventArgs) =>
        {
            if (_updatingProtocols
                || eventArgs.RowIndex < 0
                || ProtocolsGrid.Columns[eventArgs.ColumnIndex].Name != "ProtocolSelected")
            {
                return;
            }

            EnsureProtocolSelection(ProtocolsGrid.Rows[eventArgs.RowIndex]);
        };
        _presenter = new MainFormPresenter(this, coordinator, probeLauncher, machineInspector, credentialStore,
            restartStore, discoveryLauncher, userDeletion);
        _presenter.LoadSavedCredential();
        CheckButton.Click += async (_, _) => await RunAsync(_presenter.CheckAsync);
        ExportReportButton.Click += async (_, _) => await ExportReportAsync();
        ImportConfigurationButton.Click += async (_, _) => await RunAsync(ImportConfigurationTemplateAsync);
        ExportConfigurationButton.Click += async (_, _) => await RunAsync(ExportConfigurationTemplateAsync);
        PreviewConfigurationButton.Click += async (_, _) => await RunAsync(_presenter.PreviewConfigurationAsync);
        ConfigureButton.Click += async (_, _) => await RunAsync(_presenter.ConfigureAsync);
        TestConnectionButton.Click += async (_, _) =>
        {
            if (_activeProgress == _connectionProgress)
            {
                if (_operationCancellation is not { IsCancellationRequested: false } active) return;
                _connectionCancelRequested = true;
                TestConnectionButton.Enabled = false;
                await active.CancelAsync();
                return;
            }
            await RunAsync(_presenter.TestConnectionAsync, connectionOperation: true);
        };
        void StartDiscovery()
        {
            if (_isBusy || _startingDiscovery) return;
            _startingDiscovery = true;
            BeginInvoke(new Action(async () =>
            {
                try
                {
                    await RunAsync(_presenter.DiscoverOpcServersAsync);
                }
                finally { _startingDiscovery = false; }
            }));
        }
        ProgIdTextBox.DiscoveryRequested += (_, _) => StartDiscovery();
        HostTextBox.TextChanged += (_, _) =>
        {
            if (ProgIdTextBox.DroppedDown) ProgIdTextBox.DroppedDown = false;
            ProgIdTextBox.Items.Clear();
            if (!_clsidFromDiscovery) return;
            _updatingDiscoveredServer = true;
            try { ClsidTextBox.Clear(); }
            finally { _updatingDiscoveredServer = false; }
            _clsidFromDiscovery = false;
        };
        ProgIdTextBox.SelectionChangeCommitted += (_, _) => ApplyDiscoveredServerSelection();
        ProgIdTextBox.TextUpdate += (_, _) =>
        {
            if (_updatingDiscoveredServer || !_clsidFromDiscovery) return;
            _updatingDiscoveredServer = true;
            try { ClsidTextBox.Clear(); }
            finally { _updatingDiscoveredServer = false; }
            _clsidFromDiscovery = false;
        };
        ClsidTextBox.TextChanged += (_, _) =>
        {
            if (!_updatingDiscoveredServer) _clsidFromDiscovery = false;
        };
        UserNameTextBox.TextChanged += (_, _) => CredentialsChanged();
        PasswordTextBox.TextChanged += (_, _) => CredentialsChanged();
        PasswordVisibilityButton.Click += (_, _) => TogglePasswordVisibility();
        var userActionsMenu = new ContextMenuStrip(components!)
        {
            Font = UiTheme.BodyFont(),
            ShowImageMargin = false,
            ShowCheckMargin = false,
            Renderer = new UserActionsMenuRenderer()
        };
        var clearCredentials = UiBindings.Bind(new ToolStripMenuItem { Name = "ClearSavedCredential" },
            "Text", () => UiText.Get("App.Configuration.ClearCredentials"));
        var deleteLocalUser = UiBindings.Bind(new ToolStripMenuItem { Name = "DeleteLocalUser" },
            "Text", () => UiText.Get("App.Configuration.DeleteLocalAccount"));
        CreateUserMenuItem.Click += async (_, _) =>
        {
            if (_userCreationAvailable && !_isBusy)
                await RunAsync(_presenter.CreateUserAsync);
        };
        clearCredentials.Click += (_, _) => _presenter.ClearSavedCredential();
        deleteLocalUser.Click += async (_, _) => await RunAsync(_presenter.DeleteLocalUserAsync);
        userActionsMenu.Items.AddRange([CreateUserMenuItem, deleteLocalUser, new ToolStripSeparator(), clearCredentials]);
        userActionsMenu.Opening += (_, _) =>
        {
            CreateUserMenuItem.Enabled = !_isBusy && _userCreationAvailable;
            deleteLocalUser.Enabled = !_isBusy && userDeletion is not null
                && !string.IsNullOrWhiteSpace(UserName);
        };
        UserActionsButton.ContextMenuStrip = userActionsMenu;
        UserActionsButton.Click += (_, _) => userActionsMenu.Show(UserActionsButton, 0, UserActionsButton.Height);
        InitializeCredentialAutoValidation();
        InitializeWindowLifetime();
        InitializeGridCopy();
        InitializeMonitoringContextMenus();
        InitializeWorkflow();
        InitializeNetworkServer();
        InitializeLanguageSwitching();
        LoadConnectionHistory();
        SetBusy(false);
        UpdateConnectionIdentity();
        ThemedToolTip.AttachAutomatic(this, components!);
        ThemedEditMenu.AttachTree(this);
        void ReadAuthentication()
        {
            if (readBasicConfiguration is null) return;
            var result = readBasicConfiguration();
            var value = result.Value;
            UpdateAuthenticationSelection(result.IsSuccess && value is not null
                ? DcomAuthenticationLevels.RegistryValueMessage(value.AuthenticationLevelValueValid
                    ? value.ExplicitAuthenticationLevel : int.MinValue) : null);
            if (result.Error is { } error) AppendLog(UiText.Render(error.MessageText, error.Message));
        }
        ReadAuthentication();
        MainTabs.SelectedIndexChanged += (_, _) => { if (MainTabs.SelectedIndex == 1) ReadAuthentication(); };
    }

    public string UserName => UserNameTextBox.Text.Trim();
    public string Password => PasswordTextBox.Text;

    public ConnectionProbeRequest GetProbeRequest()
    {
        if (!int.TryParse(PortTextBox.Text.Trim(), out var port) || port is < 1 or > 65535)
            throw BackendText.TextException<ArgumentException>(BackendText.B("Probe.InvalidPort"));
        var text = ClsidTextBox.Text.Trim();
        if (text.Length == 0) return new(HostTextBox.Text, ProgIdTextBox.Text, port: port);
        if (!Guid.TryParse(text, out var clsid)) throw BackendText.TextException<ArgumentException>(LocalizedText.Resource("App.MainForm.InvalidCLSIDFormat"));
        return new ConnectionProbeRequest(HostTextBox.Text, ProgIdTextBox.Text, clsid, port);
    }

    public OpcServerDiscoveryRequest GetDiscoveryRequest()
    {
        if (!int.TryParse(PortTextBox.Text.Trim(), out var port) || port is < 1 or > 65535)
            throw BackendText.TextException<ArgumentException>(BackendText.B("Probe.InvalidPort"));
        return new OpcServerDiscoveryRequest(HostTextBox.Text, port);
    }

    public void ShowDiscoveredOpcServers(OpcServerDiscoveryResult result)
    {
        var currentProgId = ProgIdTextBox.Text;
        _updatingDiscoveredServer = true;
        try
        {
            if (_clsidFromDiscovery)
            {
                ClsidTextBox.Clear();
                _clsidFromDiscovery = false;
            }
            ProgIdTextBox.BeginUpdate();
            ProgIdTextBox.Items.Clear();
            foreach (var server in result.Servers) ProgIdTextBox.Items.Add(new DiscoveredServerItem(server));
            ProgIdTextBox.EndUpdate();
            ProgIdTextBox.SelectedIndex = -1;
            ProgIdTextBox.Text = currentProgId;
        }
        finally { _updatingDiscoveredServer = false; }

        foreach (var check in result.NetworkChecks)
            AppendLog($"{check.Name}: {UiText.Render(check.Detail)}");
        foreach (var server in result.Servers)
        {
            var categories = string.Join(", ", server.Categories.Select(CategoryText));
            AppendLog(UiText.Get("App.Discovery.ServerLog", server.DisplayName, server.ProgId,
                server.Clsid.ToString("B"), categories));
        }
        foreach (var issue in result.Issues)
            AppendLog(UiText.Get("App.Discovery.IssueLog", issue.Category is null ? "—" : CategoryText(issue.Category.Value),
                issue.Code, issue.Message));

        var summary = result.Servers.Count == 0
            ? UiText.Get("App.Discovery.Empty")
            : UiText.Get("App.Discovery.Completed", result.Servers.Count, $"{result.Elapsed.TotalSeconds:F1}");
        AppendLog(summary);
        if (result.Servers.Count == 0)
            SelectableMessageDialog.Show(this, summary, UiText.Get("App.Discovery.Button"),
                MessageBoxButtons.OK, MessageBoxIcon.Information, guide: GuideTopic.Discovery);
    }

    private void ApplyDiscoveredServerSelection()
    {
        if (ProgIdTextBox.SelectedItem is not DiscoveredServerItem item) return;
        _updatingDiscoveredServer = true;
        try
        {
            ProgIdTextBox.Text = item.Server.ProgId;
            ClsidTextBox.Text = item.Server.Clsid.ToString("B");
            _clsidFromDiscovery = true;
        }
        finally { _updatingDiscoveredServer = false; }
    }

    private static string CategoryText(OpcServerRegistrationCategory category) => category switch
    {
        OpcServerRegistrationCategory.Da10 => "DA 1.0",
        OpcServerRegistrationCategory.Da20 => "DA 2.0",
        OpcServerRegistrationCategory.Da30 => "DA 3.0",
        _ => category.ToString()
    };

    private sealed record DiscoveredServerItem(OpcServerDescriptor Server)
    {
        public override string ToString() => $"{Server.DisplayName} — {Server.ProgId}";
    }

    public IReadOnlyList<DcomPermissionSelection> GetSelectedPermissions()
    {
        var result = new List<DcomPermissionSelection>();
        foreach (DataGridViewRow row in PermissionsGrid.Rows)
        {
            var definition = (DcomPermissionGridRowDefinition)row.Tag!;
            var columns = DcomPermissionGridLayout.ApplicableColumns(definition.Area);
            if (!columns.Any(column => Checked(row, column) != (row.Cells[column].Tag is true)))
                continue;
            var sid = SidValue.Parse(row.Cells["Sid"].Value!.ToString()!);
            var rights = columns
                .Aggregate(DcomRights.None, (current, column) =>
                    Checked(row, column)
                        ? current | PermissionRight(column)
                        : current);

            var originalKnown = row.Cells["Sid"].Tag is true;
            if (originalKnown || rights != DcomRights.None)
            {
                result.Add(new DcomPermissionSelection(
                    sid,
                    DcomPermissionGridLayout.AclKind(definition.Area, definition.Scope),
                    rights,
                    ReplaceExisting: originalKnown));
            }
        }

        return result;
    }

    public DcomBasicConfigurationRequest GetBasicConfigurationRequest()
    {
        var selected = AuthenticationLevelComboBox.SelectedIndex < 0
            || AuthenticationLevelComboBox.SelectedIndex == _authenticationSelectionBaseline
            ? DcomAuthenticationLevelChoice.KeepCurrent
            : (DcomAuthenticationLevelChoice)(AuthenticationLevelComboBox.SelectedIndex + 1);
        var protocols = SelectedProtocolCodes();
        var selectionChanged = !protocols.SequenceEqual(_protocolSelectionBaseline);
        return new DcomBasicConfigurationRequest(selected,
            ConfigurationTemplateDraftMapper.ResolveRequestedProtocols(
                SelectedRepairs.HasFlag(EnvironmentRepair.DefaultProtocol),
                selectionChanged,
                protocols));
    }

    public bool IncludeEnvironmentRepairs => SelectedRepairs != EnvironmentRepair.None;

    public void ShowSnapshot(EnvironmentSnapshot snapshot)
    {
        var services = string.Join(", ", snapshot.Services.Select(x => $"{x.Name}:{UiText.Get(x.IsRunning ? "Common.Running" : "Common.StoppedMissing")}"));
        AppendLog(UiText.Get("App.MainForm.EnvironmentArchitectureAdministrator", snapshot.WindowsVersion, snapshot.OsArchitecture, UiText.Get(snapshot.IsAdministrator ? "Common.Yes" : "Common.No"), services));
    }

    public void ShowPlan(ConfigurationPlan plan)
    {
        if (_activeProgress != _configurationProgress) _configurationProgress.Visible = false;
        _planGuide.SetTopic(null);
        _previewChanges = plan.Changes;
        _lastConfigurationRun = null;
        _importedDraft = null;
        _showConfigurationChanges();
        RenderConfigurationSummary();
        AppendLog(UiText.Get("App.MainForm.PreviewReadyPlanActualChanges", plan.PlanId, plan.Changes.Count));
        foreach (var change in plan.Changes) AppendLog($"  [{UiText.Render(OpcDisplay.PlanCategory(change))}] {UiText.Render(OpcDisplay.PlanTarget(change))}：{UiText.Render(change.DescriptionText, change.Description)}");
    }

    public void ShowError(OperationError error)
    {
        var text = UiText.Get("App.MainForm.StageCode", UiText.Render(error.MessageText, error.Message), error.Stage, error.Code);
        if (error.Suggestion is not null) text += UiText.Get("App.MainForm.Suggestion", UiText.Render(error.SuggestionText, error.Suggestion));
        AppendLog(UiText.Get("App.MainForm.Failed", error.Stage, error.Code, UiText.Render(error.MessageText, error.Message), UiText.Render(error.SuggestionText, error.Suggestion)));
        if (_opcWorkBusy)
        {
            BindOpcStatusText(() => UiText.Render(error.MessageText, error.Message));
            return;
        }
        if (_connectionOperation)
        {
            _currentConnection = _pendingConnectionHistory;
            _probeRender = () => RenderProbeError(error);
            RenderProbeError(error);
            SaveConnectionHistory(_currentConnection);
            return;
        }
        ShowOperationDialog(() => SelectableMessageDialog.Show(
            this, text, UiText.Get("App.MainForm.OperationFailed"), MessageBoxButtons.OK, MessageBoxIcon.Error,
            guide: GuideTopics.Error(error.Stage, error.Code)));
    }

    public void ShowProbeResult(ConnectionProbeResult result)
    {
        _currentConnection = _pendingConnectionHistory;
        _probeRender = () => RenderProbeResult(result);
        RenderProbeResult(result);
        if (_connectionOperation && !result.Success) SaveConnectionHistory(_currentConnection);
        AppendLog(_connectionDiagnosticText);
    }

    private void RenderProbeResult(ConnectionProbeResult result)
    {
        _connectionProbe = result;
        _connectionSummaryRender?.Invoke();
        UiBindings.Forget(ConnectionLogTextBox, "Text");
        var title = result.Success ? UiText.Get("App.MainForm.ConnectionTestPassed") : UiText.Get("App.MainForm.ConnectionTestFailed");
        var guide = GuideTopics.Probe(result);
        var message = UiText.Render(result.MessageText, result.Message);
        var elapsed = $"{result.Elapsed.TotalSeconds:F1}";
        var text = result.MessageText?.Key == "App.Progress.ProbeTimeout"
            ? UiText.Get("App.Probe.TimeoutElapsed", message, elapsed)
            : UiText.Get("App.MainForm.StageElapsedSeconds", message, UiText.Get("App.Probe.Stage." + result.Stage), elapsed);
        if (result.Code is not null && !(result.Stage == ProbeStage.Timeout && result.Code == "timeout"))
            text += UiText.Get("App.MainForm.Code", result.Code);
        if (result.Suggestion is not null || !result.Success)
            text += ReportSection("App.Connection.Recommendations", result.Suggestion is not null
                ? UiText.Render(result.SuggestionText, result.Suggestion) : GuideTopics.NextStep(guide));
        if (result.NetworkChecks.Count > 0)
            text += ReportSection("App.Connection.NetworkChecks",
                string.Join("\r\n", result.NetworkChecks.Select(check => check.Name + ": " + UiText.Render(check.Detail))));
        if (!string.IsNullOrEmpty(result.FailureDetail))
            text += ReportSection("App.Connection.OriginalError", result.FailureDetail);
        if (result.CleanupCode is not null) text += "\r\n" + UiText.Get("App.Probe.CleanupCode", result.CleanupCode);
        var contextText = result.ExecutionContext is { } context
            ? UiText.Get("App.Probe.ExecutionContext", context.AttemptId, context.StartedAt.ToLocalTime().ToString("O"),
                context.FinishedAt.ToLocalTime().ToString("O"), context.ClientMachine, context.LocalAccount,
                context.LocalSid, context.ProcessId, context.ActivationPath) : "";
        if (contextText.Length > 0) text += ReportSection("App.Connection.ExecutionInfo", contextText);
        if (result.Success && result.VerifiedInterfaces.Count > 0)
            text += "\r\n" + UiText.Get("App.Discovery.VerifiedInterfaces",
                string.Join(", ", result.VerifiedInterfaces));
        ShowConnectionDetails(title + "\r\n" + text, result.Success, guide);
    }

    public void ShowInspection(MachineInspectionSnapshot snapshot)
    {
        using var scroll = new GridScrollPosition(InspectionGrid);
        var selectedRepairs = _hasConfigurationDraft ? SelectedRepairs : EnvironmentRepair.None;
        _lastInspection = snapshot;
        ExportReportButton.Enabled = !_isBusy;

        _inspectionReferenceLink.Enabled = snapshot.Items.Any(item => item.CategoryId == "Backend.OpcSecurity.Category");
        InspectionGrid.Rows.Clear();
        foreach (var item in snapshot.DiagnosticItems)
        {
            var display = OpcDisplay.For(item);
            var index = InspectionGrid.Rows.Add(
                UiText.Render(display?.Category ?? item.CategoryText, item.Category),
                UiText.Render(display?.Name ?? item.NameText, item.Name),
                UiText.Render(item.ValueText, item.Value),
                UiText.Render(item.RequiredValueText, item.RequiredValue),
                StatusText(item.Status),
                UiText.Render(item.DetailText, item.Detail));
            var row = InspectionGrid.Rows[index];
            row.Tag = item;
            SetInspectionTips(row.Cells, display);
            if (item.CategoryId == "Backend.OpcSecurity.Category")
                foreach (DataGridViewCell cell in row.Cells)
                    cell.ToolTipText = UiText.Get("App.Inspection.EvidenceDetailHint");
            row.DefaultCellStyle.BackColor = UiTheme.Surface;
            row.DefaultCellStyle.ForeColor = UiTheme.Text;
            row.Cells["InspectionCategory"].Style.BackColor = UiTheme.SurfaceRaised;
            row.Cells["InspectionCategory"].Style.ForeColor = UiTheme.MutedText;
            row.Cells["InspectionCategory"].Style.Font = UiTheme.GridFont(strong: true);
            GuideTopics.Inspection(row.Cells["InspectionDetail"], item);
            row.Cells["InspectionStatus"].Style.ForeColor = item.Status switch
            {
                InspectionStatus.Passed => UiTheme.Success,
                InspectionStatus.Warning or InspectionStatus.Unverified => UiTheme.Amber,
                InspectionStatus.Failed or InspectionStatus.ReadFailed => UiTheme.Red,
                InspectionStatus.Information or InspectionStatus.Read => UiTheme.Accent,
                _ => UiTheme.Text
            };
        }

        ShowDcomRolePermissions(snapshot.DcomRolePermissions);

        var authentication = snapshot.Items.FirstOrDefault(item =>
            item.Category == "DCOM" && (item.NameText?.Key == "Backend.Dcom.Authentication" || item.Name == "默认身份验证级别"));
        UiBindings.Bind(AuthenticationCurrentValueLabel, "Text", () => authentication is null
            ? UiText.Get("App.MainForm.NotRead")
            : UiText.Render(authentication.ValueText, authentication.Value));
        UpdateAuthenticationSelection(authentication?.ValueText);
        _applyingInspection = true;
        try
        {
            if (!_hasConfigurationDraft || ImportedConfigurationTemplateActive)
                ShowProtocols(_hasConfigurationDraft ? SelectedProtocolCodes() : null);
            ShowRepairOptions(snapshot, selectedRepairs);
        }
        finally { _applyingInspection = false; }

        var counts = snapshot.CountResults();
        _inspectionChromeRender = () => RenderInspectionChrome(snapshot, counts);
        InspectionGrid.ClearSelection();
        InspectionGrid.CurrentCell = null;
        RenderSelectedInspectionDetail();
        _inspectionChromeRender();
        AppendLog(UiText.Get("App.MainForm.ConfigurationCheckCompleteTotalConfiguredNotConfigured",
            counts.Total, counts.Configured, counts.Failures, counts.Warnings));
        _applyingInspection = true;
        try
        {
            if (!_hasConfigurationDraft || ImportedConfigurationTemplateActive)
                ApplyExistingPermissions(snapshot.DcomConfigurationPermissions, preserveSelection: _hasConfigurationDraft);
            if (_hasConfigurationDraft) AppendLog(UiText.Get("App.MainForm.CheckResultsUpdatedUnappliedSelectionsArePreserved"));
        }
        finally { _applyingInspection = false; }
        if (!_hasConfigurationDraft) _configurationBaseline = ConfigurationSelectionState();
        _inspectionCompleted = snapshot.DcomConfigurationPermissions.Count > 0;
        _previewChanges = null;
        _showConfigurationChanges();
        RenderConfigurationSummary();
    }

    public void ShowInspectionTab() => MainTabs.SelectedIndex = 0;

    public bool Confirm(string title, string message, bool highRisk = false)
        => ShowOperationDialog(() => SelectableMessageDialog.Show(this, message, title, MessageBoxButtons.YesNo,
            highRisk ? MessageBoxIcon.Warning : MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2)) == DialogResult.Yes;

    private DialogResult ShowOperationDialog(Func<DialogResult> show)
    {
        // Waiting for the user to acknowledge a dialog is not execution time.
        var paused = _activeProgress == _configurationProgress ? _operationCancellation : null;
        paused?.CancelAfter(Timeout.InfiniteTimeSpan);
        if (paused is not null) _operationElapsed.Stop();
        try
        {
            return show();
        }
        finally
        {
            if (paused is not null && !IsDisposed && !Disposing)
            {
                var remaining = ConfigurationTimeout - _operationElapsed.Elapsed;
                if (remaining <= TimeSpan.Zero) paused.Cancel();
                else paused.CancelAfter(remaining);
                _operationElapsed.Start();
            }
        }
    }

    public void SetBusy(bool busy)
    {
        if (busy) HideReportSuccess();
        _isBusy = busy;
        CheckButton.Enabled = !busy;
        ExportReportButton.Enabled = !busy && _lastInspection is not null;

        ConfigurationChangesTabButton.Enabled = !busy || _activeProgress is not null;
        ConfigurationTemplateButton.Enabled = ConfigurationChangesTabButton.Enabled;
        ImportConfigurationButton.Enabled = !busy;
        ExportConfigurationButton.Enabled = !busy;
        PreviewConfigurationButton.Enabled = !busy && _inspectionCompleted;
        ConfigureButton.Enabled = !busy && _inspectionCompleted && !_configurationFinishing;
        var testing = _activeProgress == _connectionProgress;
        TestConnectionButton.Enabled = !busy || testing && !_connectionCancelRequested;
        ((ThemedButton)TestConnectionButton).Icon = testing ? ThemedButtonIcon.Stop : ThemedButtonIcon.Play;
        _connectionDetails.Visible = !busy || !_connectionOperation;
        UiBindings.Bind(TestConnectionButton, "Text", () => UiText.Get(
            _activeProgress == _connectionProgress ? "App.Progress.CancelTest" : "App.MainForm_Designer.TestConnection"));
        UiBindings.Bind(ConfigureButton, "Text", () => UiText.Get(
            _activeProgress == _configurationProgress ? "App.Progress.ApplyingButton" : "App.MainForm_Designer.ApplyConfiguration"));
        PermissionsGrid.ReadOnly = busy;
        EnvironmentRepairGrid.ReadOnly = busy;
        UserNameTextBox.ReadOnly = busy;
        PasswordTextBox.ReadOnly = busy;
        AuthenticationLevelComboBox.Enabled = !busy;
        ProtocolsGrid.ReadOnly = busy;
        CreateUserMenuItem.Enabled = !busy && _userCreationAvailable;
        UserActionsButton.Enabled = !busy;
        HostTextBox.ReadOnly = busy;
        PortTextBox.ReadOnly = busy;
        ProgIdTextBox.Enabled = !busy;
        ClsidTextBox.ReadOnly = busy;
        SetNetworkBusy(busy);
        UpdateOpcNodeButtons();
        UpdateConnectionIdentity();
        UseWaitCursor = busy && _activeProgress is null;
        if (!busy) QueueCredentialAutoValidation();
    }

    public void ClearPasswords()
    {
        PasswordTextBox.Clear();
        PasswordTextBox.UseSystemPasswordChar = true;
        UiBindings.Bind(PasswordVisibilityButton, "AccessibleName", () => UiText.Get("App.MainForm.ShowPassword"));
    }

    public void SetCredentials(LocalCredential credential)
    {
        UserNameTextBox.Text = credential.UserName;
        PasswordTextBox.Text = credential.Password;
        PasswordTextBox.UseSystemPasswordChar = true;
        UiBindings.Bind(PasswordVisibilityButton, "AccessibleName", () => UiText.Get("App.MainForm.ShowPassword37"));
        UpdateConnectionIdentity();
    }

    public void ClearCredentials()
    {
        UserNameTextBox.Clear();
        ClearPasswords();
        UpdateConnectionIdentity();
    }

    public void ShowUserStatus(string message, bool canCreate, bool isSuccess)
    {
        UiBindings.Forget(UserStatusLabel, "Text");
        _userStatusMessage = () => message;
        _userCreationAvailable = canCreate;
        UserStatusLabel.Text = message;
        _userGuide.SetTopic(isSuccess ? null : canCreate ? GuideTopic.MissingUser : GuideTopic.User);
        UserStatusLabel.ForeColor = isSuccess
            ? UiTheme.Success
            : canCreate
                ? UiTheme.Amber
                : UiTheme.Red;
        UpdateUserStatusVisual(canCreate, isSuccess, neutral: false);
    }

    public void AppendLog(string message)
    {
        if (_refreshingLanguage) return;
        OperationLogTextBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\r\n");
        _logEntryCount++;
        UpdateLogBarCaption();
    }

    private async Task RunAsync(
        Func<CancellationToken, Task> action,
        bool connectionOperation = false)
    {
        if (_isBusy || IsDisposed || Disposing) return;
        var configuration = action == _presenter.ConfigureAsync;
        if (configuration && _configurationFinishing) return;
        _opcCancellation?.Cancel();
        _operationCancellation?.Dispose();
        _operationCancellation = new CancellationTokenSource();
        var token = _operationCancellation.Token;
        _operationElapsed.Restart();
        _activeProgress = connectionOperation ? _connectionProgress : configuration ? _configurationProgress : null;
        if (_activeProgress is not null)
        {
            _operationCancellation.CancelAfter(configuration ? ConfigurationTimeout : ConnectionProbeRequest.TestTimeout);
            if (configuration) _showConfigurationChanges();
            _activeProgress.Start();
        }
        MarkCredentialValidationHandled(action.Method.Name);
        _connectionOperation = connectionOperation;
        _connectionCancelRequested = false;
        if (connectionOperation) BeginConnectionHistory();
        if (connectionOperation)
        {
            _probeRender = null;
            ResetConnectionDetails();
        }
        if (connectionOperation) _connectionResultsTabs.SelectedIndex = 0;
        if (connectionOperation) UiBindings.Bind(ConnectionLogTextBox, "Text", () => UiText.Get("App.MainForm.ValidatingCredentialsAndCheckingConnectionPrerequisitesPlease"));
        SetBusy(true);
        SetOperationStage(action.Method.Name switch
        {
            "ConfigureAsync" => UiText.Get("App.MainForm.ReadingConfigurationAndPreparingAChangePlan"),
            "TestConnectionAsync" => UiText.Get("App.MainForm.UserValidationAndConnectionPreflight"),
            "DiscoverOpcServersAsync" => UiText.Get("App.Discovery.InProgress"),
            "CheckAsync" => UiText.Get("App.MainForm.CheckingCurrentConfiguration"),
            "VerifyUserAsync" => UiText.Get("App.MainForm.ValidatingOPCUser"),
            "VerifyUserSilentlyAsync" => UiText.Get("App.MainForm.ValidatingOPCUser"),
            "CreateUserAsync" => UiText.Get("App.MainForm.CreatingOPCUser"),
            _ => UiText.Get("App.MainForm.Processing")
        });
        _operationTimer?.Start();
        var work = Task.CompletedTask;
        try
        {
            if (!_opcWork.IsCompleted) await _opcWork.WaitAsync(token);
            token.ThrowIfCancellationRequested();
            work = action(token);
            await work.WaitAsync(token);
            if (connectionOperation && _connectionProbe is { Success: true })
                SaveConnectionHistory(_currentConnection);
        }
        catch (OperationCanceledException) when (_activeProgress is not null && token.IsCancellationRequested
            && !IsDisposed && !Disposing)
        {
            if (_connectionCancelRequested)
            {
                ShowCancelledConnection(_connectionProgress.CurrentStep, _operationElapsed.Elapsed);
                _ = ObserveCancelledWorkAsync(work, false);
            }
            else HandleTimeout(work);
        }
        catch (OperationCanceledException)
        {
            if (connectionOperation && _pendingConnectionHistory is { } pending)
                SaveConnectionHistory(pending with { Details = UiText.Get("App.MainForm.OperationCancelled") });
            if (!IsDisposed && !Disposing) AppendLog(UiText.Get("App.MainForm.OperationCancelled"));
        }
        catch (Exception exception)
        {
            if (!IsDisposed && !Disposing)
                ShowError(new("application", exception.HResult.ToString("X8"), BackendText.FromException(exception), ErrorConfidence.Confirmed));
        }
        finally
        {
            if (!IsDisposed && !Disposing)
            {
                _operationTimer?.Stop();
                _operationCancellation?.CancelAfter(Timeout.InfiniteTimeSpan);
                _operationElapsed.Stop();
                if (_activeProgress is not null) _activeProgress.Visible = false;
                _activeProgress = null;
                SetBusy(false);
            }
            _connectionOperation = false;
        }
    }

    private void CredentialsChanged()
    {
        _includeTemplatePassword.Checked = false;
        if (_applyingInspection) return;
        _presenter.InvalidateConfiguration();
        _presenter.InvalidateConfigurationPlan();
        TestConnectionButton.Enabled = !_isBusy;
        ShowLocalizedUserStatus(() => UiText.Get("App.Configuration.AutoValidatePending"), canCreate: false, isSuccess: false, neutral: true);
        CredentialInputsChanged();
        UpdateConnectionIdentity();
    }

    private void UpdateConnectionIdentity()
    {
        UiBindings.Bind(ConnectionIdentityLabel, "Text", () => _presenter.UserVerified
            ? UiText.Get("App.MainForm.TestUserValidatedPrerequisitesWillBeChecked", UserName)
            : string.IsNullOrWhiteSpace(UserName)
                ? UiText.Get("App.MainForm.TestIdentityEnterAnOPCUserFirst")
                : UiText.Get("App.MainForm.TestUserCredentialsAndLocalPrerequisitesWill", UserName));
    }

    private void AddPermissionRows()
    {
        foreach (var definition in DcomPermissionGridLayout.Rows)
        {
            var index = PermissionsGrid.Rows.Add(
                PermissionAreaText(definition.Area),
                PermissionScopeText(definition.Scope),
                definition.PrincipalName,
                definition.PrincipalKey,
                false,
                false,
                false,
                false,
                false,
                false,
                UiText.Get("App.MainForm.NotChecked"));
            var row = PermissionsGrid.Rows[index];
            row.Tag = definition;
            row.Cells["PermissionArea"].Style.BackColor = UiTheme.SurfaceRaised;
            row.Cells["PermissionArea"].Style.ForeColor = UiTheme.MutedText;
            row.Cells["PermissionScope"].Style.BackColor = UiTheme.SurfaceRaised;
            row.Cells["PermissionScope"].Style.ForeColor = UiTheme.MutedText;
            var applicableColumns = DcomPermissionGridLayout.ApplicableColumns(definition.Area);
            foreach (var column in ConfigurablePermissionColumnNames)
            {
                if (applicableColumns.Contains(column))
                {
                    var cell = row.Cells[column];
                    cell.Tag = false;
                    StyleEditablePermissionCell(cell);
                }
                else
                {
                    SetNotApplicable(row, column);
                }
            }
        }

        ResetPermissionGridVisualState();
    }

    private static bool Checked(DataGridViewRow row, string column) => row.Cells[column].Value is true;

    private void TogglePermissionColumn(int columnIndex)
    {
        if (_isBusy || columnIndex < 0 || columnIndex >= PermissionsGrid.Columns.Count)
        {
            return;
        }

        var columnName = PermissionsGrid.Columns[columnIndex].Name;
        if (!ConfigurablePermissionColumnNames.Contains(columnName, StringComparer.Ordinal))
        {
            return;
        }

        var editableCells = PermissionsGrid.Rows
            .Cast<DataGridViewRow>()
            .Select(row => row.Cells[columnName])
            .OfType<DataGridViewCheckBoxCell>()
            .Where(cell => !cell.ReadOnly)
            .ToArray();
        var target = DcomPermissionGridLayout.BulkSelectionTarget(
            editableCells.Select(cell => cell.Value is true));
        foreach (var cell in editableCells)
        {
            cell.Value = target;
            StyleEditablePermissionCell(cell);
        }

        ResetPermissionGridVisualState();
    }

    private void ApplyExistingPermissions(IReadOnlyList<DcomRolePermissionState> states, bool preserveSelection = false)
    {
        foreach (DataGridViewRow row in PermissionsGrid.Rows)
        {
            var definition = (DcomPermissionGridRowDefinition)row.Tag!;
            var state = states.FirstOrDefault(candidate =>
                candidate.Area == definition.Area
                && candidate.Scope == definition.Scope
                && candidate.Sid.Value == definition.PrincipalKey);
            row.Cells["Sid"].Tag = state is not null;
            foreach (var column in DcomPermissionGridLayout.ApplicableColumns(definition.Area))
            {
                var cell = row.Cells[column];
                var exists = state?.Rights.HasFlag(PermissionRight(column)) == true;
                cell.Tag = exists;
                if (!preserveSelection) cell.Value = exists;
                cell.ReadOnly = false;
                StyleEditablePermissionCell(cell);
            }
            if (state is null)
            {
                row.Cells["PermissionStatus"].Value = UiText.Get("App.MainForm.ReadFailed");
                StyleRoleCell(row.Cells["Principal"], DcomPermissionOrigin.Absent, configured: false);
                StyleRoleCell(row.Cells["PermissionStatus"], DcomPermissionOrigin.Absent, configured: false);
                continue;
            }

            row.Cells["PermissionStatus"].Value = ConfigurationPermissionStatusText(state);
            StyleRoleCell(row.Cells["Principal"], state.Origin, state.IsConfigured);
            StyleRoleCell(row.Cells["PermissionStatus"], state.Origin, state.IsConfigured);
        }

        ResetPermissionGridVisualState();
    }

    private void ResetPermissionGridVisualState()
    {
        PermissionsGrid.ClearSelection();
        PermissionsGrid.CurrentCell = null;
        PermissionsGrid.Invalidate();
    }

    private static void SetNotApplicable(DataGridViewRow row, string column)
    {
        var cell = new DataGridViewTextBoxCell
        {
            Value = "—"
        };
        cell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        cell.Style.BackColor = UiTheme.Disabled;
        cell.Style.ForeColor = UiTheme.FaintText;
        row.Cells[column] = cell;
        cell.ReadOnly = true;
    }

    private static void StyleEditablePermissionCell(DataGridViewCell cell)
    {
        var original = cell.Tag is true;
        var selected = cell.Value is true;
        cell.Style.BackColor = UiTheme.Surface;
        cell.Style.ForeColor = UiTheme.Text;
        cell.Style.SelectionBackColor = UiTheme.Surface;
        cell.Style.SelectionForeColor = UiTheme.Text;
        if (original == selected)
        {
            UiBindings.Bind(cell, "ToolTipText", () => original
                ? UiText.Get("App.MainForm.PermissionExistsUncheckToRemoveAfterConfirmation")
                : UiText.Get("App.MainForm.PermissionIsAbsentCheckToAddAfter"));
            return;
        }

        UiBindings.Bind(cell, "ToolTipText", () => selected ? UiText.Get("App.MainForm.ThisPermissionWillBeAdded") : UiText.Get("App.MainForm.ThisPermissionWillBeRemoved"));
    }

    private void TogglePasswordVisibility()
    {
        SetPasswordVisibility(PasswordTextBox.UseSystemPasswordChar);
        PasswordTextBox.Focus();
        PasswordTextBox.SelectionStart = PasswordTextBox.TextLength;
    }

    private void SetPasswordVisibility(bool showPassword)
    {
        PasswordTextBox.UseSystemPasswordChar = !showPassword;
        UiBindings.Bind(PasswordVisibilityButton, "AccessibleName", () => showPassword ? UiText.Get("App.MainForm.HidePassword") : UiText.Get("App.MainForm.ShowPassword61"));
        PasswordVisibilityButton.Icon = showPassword
            ? ThemedButtonIcon.HidePassword : ThemedButtonIcon.ShowPassword;
    }

    private void ShowProtocols(IReadOnlyList<string>? selected)
    {
        using var scroll = new GridScrollPosition(ProtocolsGrid);
        _updatingProtocols = true;
        try
        {
            ProtocolsGrid.Rows.Clear();
            // Only the inspection tells us what is already configured on this machine.
            var protocols = _lastInspection?.DcomProtocols ?? [];
            const string tcp = DcomProtocols.ConnectionOrientedTcpIp;
            if (_lastInspection is not null && protocols.Count == 0)
                protocols = [new(tcp, DcomProtocols.DisplayName(tcp), false)];
            var configured = protocols.Where(p => p.IsConfigured).Select(p => p.Code).ToArray();
            var fallback = protocols.Count > 0 && configured.Length == 0;
            _protocolSelectionBaseline = fallback
                ? [protocols.FirstOrDefault(p => p.Code == tcp)?.Code ?? protocols[0].Code]
                : configured;
            var displayed = protocols;
            if (selected is { Count: > 0 })
            {
                displayed = selected.Select(code => protocols.FirstOrDefault(p => p.Code == code)
                        ?? new DcomProtocolState(code, DcomProtocols.DisplayName(code), false))
                    .Concat(protocols.Where(p => !selected.Contains(p.Code))).ToArray();
            }
            else selected = null;
            foreach (var protocol in displayed)
            {
                var index = ProtocolsGrid.Rows.Add(
                    (selected ?? _protocolSelectionBaseline).Contains(protocol.Code),
                    UiText.Render(protocol.DisplayNameText ?? DcomProtocols.DisplayMessage(protocol.Code)),
                    protocol.Code,
                    UiText.Get("App.Protocol.CommunicationDescription"),
                    ProtocolCurrentText(protocol.Code));
                var row = ProtocolsGrid.Rows[index];
                row.Cells["ProtocolCurrent"].Style.ForeColor = protocol.IsConfigured
                    ? UiTheme.Success
                    : UiTheme.MutedText;
                row.Cells["ProtocolSelected"].Style.SelectionBackColor = UiTheme.Surface;
            }

            if (_lastInspection is null)
            {
                UiBindings.Bind(ProtocolStatusLabel, "Text", () => UiText.Get("App.MainForm_Designer.CheckTheCurrentConfigurationFirst150"));
                ProtocolStatusLabel.ForeColor = UiTheme.FaintText;
            }
            else if (selected is null && fallback)
            {
                UiBindings.Bind(ProtocolStatusLabel, "Text", () => UiText.Get("App.MainForm.NoDefaultProtocolConfiguredSystemDefaultTCP"));
                ProtocolStatusLabel.ForeColor = UiTheme.Amber;
            }
            else
            {
                UiBindings.Bind(ProtocolStatusLabel, "Text", () => UiText.Get("App.MainForm.ReadAvailableProtocolsSelectedProtocolsWillBe", displayed.Count));
                ProtocolStatusLabel.ForeColor = UiTheme.FaintText;
            }

            ProtocolsGrid.ClearSelection();
        }
        finally
        {
            _updatingProtocols = false;
        }
    }

    private string ProtocolCurrentText(string code) =>
        UiText.Get(_lastInspection is null ? "App.MainForm.NotChecked"
            : _lastInspection.DcomProtocols.Any(p => p.Code == code && p.IsConfigured)
                ? "App.MainForm.Configured" : "App.MainForm.Available");

    private void EnsureProtocolSelection(DataGridViewRow changedRow)
    {
        if (changedRow.Cells["ProtocolSelected"].Value is true
            || ProtocolsGrid.Rows.Cast<DataGridViewRow>()
                .Any(row => row.Cells["ProtocolSelected"].Value is true))
        {
            UiBindings.Bind(ProtocolStatusLabel, "Text", () => UiText.Get("App.MainForm.SelectedProtocolsWillBeAppliedInThis"));
            ProtocolStatusLabel.ForeColor = UiTheme.FaintText;
            return;
        }

        _updatingProtocols = true;
        try
        {
            changedRow.Cells["ProtocolSelected"].Value = true;
        }
        finally
        {
            _updatingProtocols = false;
        }

        UiBindings.Bind(ProtocolStatusLabel, "Text", () => UiText.Get("App.MainForm.KeepAtLeastOneDCOMDefaultProtocol"));
        ProtocolStatusLabel.ForeColor = UiTheme.Red;
        ProtocolsGrid.ClearSelection();
    }

    private static void ToggleProtocolRow(DataGridViewRow row)
    {
        var selection = row.Cells["ProtocolSelected"];
        if (selection.ReadOnly) return;
        selection.Value = selection.Value is not true;
    }

    private void ShowDcomRolePermissions(IReadOnlyList<DcomRolePermissionState> permissions)
    {
        _permissionGuide.SetTopic(permissions.Any(p => !p.IsConfigured) ? GuideTopic.Dcom : null);
        using var scroll = new GridScrollPosition(DcomRolePermissionsGrid);
        DcomRolePermissionsGrid.Rows.Clear();
        foreach (var permission in permissions)
        {
            var access = permission.Area == DcomPermissionArea.Access;
            var index = DcomRolePermissionsGrid.Rows.Add(
                UiText.Get("App.Inspection.PermissionGroup", PermissionAreaText(permission.Area)),
                PermissionScopeText(permission.Scope),
                permission.PrincipalName,
                access ? PermissionMark(permission, DcomRights.ExecuteLocal) : "—",
                access ? PermissionMark(permission, DcomRights.ExecuteRemote) : "—",
                access ? "—" : PermissionMark(permission, DcomRights.ExecuteLocal),
                access ? "—" : PermissionMark(permission, DcomRights.ExecuteRemote),
                access ? "—" : PermissionMark(permission, DcomRights.ActivateLocal),
                access ? "—" : PermissionMark(permission, DcomRights.ActivateRemote),
                PermissionStatusText(permission));

            var row = DcomRolePermissionsGrid.Rows[index];
            row.Cells["RoleArea"].Style.BackColor = UiTheme.SurfaceRaised;
            row.Cells["RoleArea"].Style.ForeColor = UiTheme.MutedText;
            row.Cells["RoleScope"].Style.BackColor = UiTheme.SurfaceRaised;
            row.Cells["RoleScope"].Style.ForeColor = UiTheme.MutedText;
            StyleInspectionPrincipalCell(row.Cells["RolePrincipal"], permission);
            StyleInspectionStatusCell(row.Cells["RoleStatus"], permission.ApplicationState);
            foreach (var columnName in PermissionColumnNames)
            {
                StylePermissionCell(row.Cells[columnName]);
            }

        }

        DcomRolePermissionsGrid.ClearSelection();
    }

    private static readonly string[] PermissionColumnNames =
    [
        "RoleLocalAccess", "RoleRemoteAccess", "RoleLocalLaunch",
        "RoleRemoteLaunch", "RoleLocalActivation", "RoleRemoteActivation"
    ];

    private static readonly string[] ConfigurablePermissionColumnNames =
    [
        "LocalAccess", "RemoteAccess", "LocalLaunch",
        "RemoteLaunch", "LocalActivation", "RemoteActivation"
    ];

    private static DcomRights PermissionRight(string column) => column switch
    {
        "LocalAccess" or "LocalLaunch" => DcomRights.ExecuteLocal,
        "RemoteAccess" or "RemoteLaunch" => DcomRights.ExecuteRemote,
        "LocalActivation" => DcomRights.ActivateLocal,
        "RemoteActivation" => DcomRights.ActivateRemote,
        _ => throw new ArgumentOutOfRangeException(nameof(column), column, null)
    };

    private static void StyleRoleCell(
        DataGridViewCell cell,
        DcomPermissionOrigin origin,
        bool configured)
    {
        if (origin == DcomPermissionOrigin.Absent)
        {
            cell.Style.BackColor = UiTheme.Disabled;
            cell.Style.ForeColor = UiTheme.FaintText;
            return;
        }

        cell.Style.BackColor = configured ? UiTheme.SuccessSurface : UiTheme.RedDark;
        cell.Style.ForeColor = configured ? UiTheme.Success : UiTheme.Red;
    }

    private static string PermissionStatusText(DcomRolePermissionState permission) =>
        permission.ApplicationState switch
        {
            DcomPermissionApplicationState.Configured => UiText.Get("App.MainForm.Configured"),
            DcomPermissionApplicationState.WindowsDefault => UiText.Get("App.MainForm.WindowsDefault"),
            _ => UiText.Get("App.MainForm.NotConfigured")
        };

    private static string ConfigurationPermissionStatusText(DcomRolePermissionState permission) =>
        permission.Origin switch
        {
            DcomPermissionOrigin.Absent => UiText.Get("App.MainForm.NotAdded"),
            DcomPermissionOrigin.WindowsDefault => UiText.Get("App.MainForm.WindowsDefault"),
            _ => permission.IsConfigured ? UiText.Get("App.MainForm.Saved") : UiText.Get("App.MainForm.InsufficientPermissions")
        };

    private static void StyleInspectionPrincipalCell(
        DataGridViewCell cell,
        DcomRolePermissionState permission)
    {
        if (permission.Origin == DcomPermissionOrigin.Absent)
        {
            cell.Style.BackColor = UiTheme.Disabled;
            cell.Style.ForeColor = UiTheme.FaintText;
            return;
        }

        StyleInspectionStatusCell(cell, permission.ApplicationState);
    }

    private static void StyleInspectionStatusCell(
        DataGridViewCell cell,
        DcomPermissionApplicationState state)
    {
        (cell.Style.BackColor, cell.Style.ForeColor) = state switch
        {
            DcomPermissionApplicationState.Configured or
                DcomPermissionApplicationState.WindowsDefault =>
                (UiTheme.SuccessSurface, UiTheme.Success),
            _ => (UiTheme.RedDark, UiTheme.Red)
        };
    }

    private static void StylePermissionCell(DataGridViewCell cell)
    {
        var value = Convert.ToString(cell.Value);
        cell.Style.BackColor = UiTheme.Surface;
        if (value == "—")
        {
            cell.Style.ForeColor = UiTheme.FaintText;
            return;
        }

        var configured = value == "✓";
        cell.Style.ForeColor = configured ? UiTheme.Success : UiTheme.Amber;
    }

    private static string PermissionMark(
        DcomRolePermissionState state,
        DcomRights permission) =>
        !state.IsPresent ? "—" : state.Rights.HasFlag(permission) ? "✓" : "×";

    private static string PermissionAreaText(DcomPermissionArea area) => area switch
    {
        DcomPermissionArea.Access => UiText.Get("App.MainForm.AccessPermissions"),
        DcomPermissionArea.LaunchAndActivation => UiText.Get("App.MainForm.LaunchAndActivation"),
        _ => area.ToString()
    };

    private static string PermissionScopeText(DcomPermissionScope scope) => scope switch
    {
        DcomPermissionScope.Restriction => UiText.Get("App.MainForm.EditLimits"),
        DcomPermissionScope.Default => UiText.Get("App.MainForm.EditDefaults"),
        _ => scope.ToString()
    };

    private static string StatusText(InspectionStatus status) => status switch
    {
        InspectionStatus.Passed => UiText.Get("App.Inspection.Healthy"),
        InspectionStatus.Information => UiText.Get("App.MainForm.Information"),
        InspectionStatus.Warning => UiText.Get("App.Inspection.Review"),
        InspectionStatus.Failed => UiText.Get("App.Inspection.Failed"),
        InspectionStatus.Read => UiText.Get("App.Inspection.Read"),
        InspectionStatus.Unverified => UiText.Get("App.Inspection.Unverified"),
        InspectionStatus.ReadFailed => UiText.Get("App.Inspection.ReadFailed"),
        _ => status.ToString()
    };

    private sealed class UserActionsMenuRenderer : ToolStripProfessionalRenderer
    {
        public UserActionsMenuRenderer() => RoundedEdges = false;

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected)
            {
                base.OnRenderMenuItemBackground(e);
                return;
            }

            using var brush = new SolidBrush(UiTheme.Selection);
            e.Graphics.FillRectangle(brush, new Rectangle(Point.Empty, e.Item.Size));
        }
    }
}
