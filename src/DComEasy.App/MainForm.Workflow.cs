using DComEasy.Core.Localization;
using DComEasy.Core.Environment;
using DComEasy.Core.Configuration;
using DComEasy.Core.Common;
using DComEasy.Core.Connections;

namespace DComEasy.App;

public partial class MainForm
{
    private bool _hasConfigurationDraft;
    private int _authenticationSelectionBaseline = -1;

    private void UpdateAuthenticationSelection(LocalizedText? value)
    {
        UiBindings.Bind(AuthenticationCurrentValueLabel, "Text", () => value is null
            ? UiText.Get("App.MainForm.NotRead") : UiText.Render(value, ""));
        var index = value?.Key switch
        {
            "Backend.Authentication.None" => 0,
            "Backend.Authentication.Default" or "Backend.Authentication.Connect" => 1,
            "Backend.Authentication.Call" => 2,
            "Backend.Authentication.Packet" => 3,
            "Backend.Authentication.PacketIntegrity" => 4,
            "Backend.Authentication.PacketPrivacy" => 5,
            _ => -1
        };
        if (_hasConfigurationDraft)
        {
            if (ImportedConfigurationTemplateActive) _authenticationSelectionBaseline = index;
            return;
        }
        _applyingInspection = true;
        try
        {
            AuthenticationLevelComboBox.SelectedIndex = index;
            _authenticationSelectionBaseline = index;
            _configurationBaseline = ConfigurationSelectionState();
        }
        finally { _applyingInspection = false; }
    }
    private string? _configurationBaseline;
    private string[] _protocolSelectionBaseline = [];
    private bool _applyingInspection;
    private MachineInspectionSnapshot? _lastInspection;
    private System.Windows.Forms.Timer? _operationTimer;
    private readonly System.Diagnostics.Stopwatch _operationElapsed = new();
    private readonly OperationProgressPanel _configurationProgress = new(true);
    private readonly OperationProgressPanel _connectionProgress = new(false);
    private OperationProgressPanel? _activeProgress;
    private bool _configurationFinishing;
    private static readonly TimeSpan ConfigurationTimeout = TimeSpan.FromSeconds(60);
    private Func<string> _operationStage = () => UiText.Get("App.MainForm_Workflow.PreparingOperation");
    private bool _longWaitReported;

    private void InitializeWorkflow()
    {
        _protocolSelectionBaseline = SelectedProtocolCodes();
        _configurationBaseline = ConfigurationSelectionState();
        PermissionsGrid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0
                && PermissionsGrid[e.ColumnIndex, e.RowIndex] is DataGridViewCheckBoxCell)
                MarkConfigurationDraft();
        };
        ProtocolsGrid.CellValueChanged += (_, e) =>
        {
            if (!_updatingProtocols && e.RowIndex >= 0 && e.ColumnIndex == 0)
                MarkConfigurationDraft();
        };
        AuthenticationLevelComboBox.SelectedIndexChanged += (_, _) => MarkConfigurationDraft();
        EnvironmentRepairGrid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (EnvironmentRepairGrid.IsCurrentCellDirty)
                EnvironmentRepairGrid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        EnvironmentRepairGrid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == 0) MarkConfigurationDraft();
        };
        InitializeProtocolDragging();
        _operationTimer = new System.Windows.Forms.Timer(components!) { Interval = 1000 };
        _operationTimer.Tick += (_, _) => UpdateOperationStatus();
    }

    private void MarkConfigurationDraft()
    {
        if (_applyingInspection || _isBusy) return;
        _configurationProgress.Visible = false;
        _presenter.InvalidateConfigurationPlan();
        _previewChanges = null;
        _lastConfigurationRun = null;
        _importedDraft = null;
        _planGuide.SetTopic(null);
        _hasConfigurationDraft = _configurationBaseline is not null
            && ConfigurationSelectionState() != _configurationBaseline;
        RenderConfigurationSummary();
    }

    private string ConfigurationSelectionState() => System.Text.Json.JsonSerializer.Serialize(new
    {
        Basic = GetBasicConfigurationRequest(),
        Permissions = GetSelectedPermissions(),
        SelectedRepairs
    });

    private string[] SelectedProtocolCodes() => ProtocolsGrid.Rows.Cast<DataGridViewRow>()
        .Where(row => row.Cells["ProtocolSelected"].Value is true)
        .Select(row => Convert.ToString(row.Cells["ProtocolCode"].Value)?.Trim())
        .Where(value => !string.IsNullOrWhiteSpace(value))
        .Cast<string>()
        .ToArray();

    public void ConfigurationApplied(bool success)
    {
        if (!success) return; // Keep the target for an explicit retry after partial failure.
        ImportedConfigurationTemplateActive = false;
        _hasConfigurationDraft = false;
        _authenticationSelectionBaseline = AuthenticationLevelComboBox.SelectedIndex;
        // The applied target becomes the new baseline. Keep it visible so a
        // successful write is not mistaken for reverting to KeepCurrent.
        _protocolSelectionBaseline = SelectedProtocolCodes();
        _configurationBaseline = ConfigurationSelectionState();
    }

    public void ShowExecutionResult(ConfigurationRunResult result)
    {
        _lastConfigurationRun = result;
        _previewChanges = null;
        _importedDraft = null;
        _planGuide.SetTopic(result.Success ? null : GuideTopic.Configuration);
        RenderConfigurationSummary(logExecution: true);
    }

    private string ExecutionSummary(ConfigurationRunResult result, bool logExecution)
    {
        var lines = new List<string>
        {
            UiText.Get("App.MainForm_Workflow.Plan", result.PlanId), ""
        };
        foreach (var step in result.Details)
        {
            var state = step.State switch
            {
                ConfigurationStepState.Succeeded => step.Changed ? UiText.Get("App.MainForm_Workflow.Completed") : UiText.Get("App.MainForm_Workflow.NoChangeVerified"),
                ConfigurationStepState.Failed => UiText.Get("App.MainForm_Workflow.Failed"),
                ConfigurationStepState.Skipped => UiText.Get("App.MainForm_Workflow.Skipped"),
                ConfigurationStepState.Restored => UiText.Get("App.MainForm_Workflow.FailedRestored"),
                ConfigurationStepState.RestoreFailed => UiText.Get("App.MainForm_Workflow.FailedRestorationAlsoFailed"),
                _ => step.State.ToString()
            };
            var line = $"[{state}] {UiText.Render(step.NameText, step.Name)}";
            lines.Add(line);
            if (step.Detail is not null) lines.Add(UiText.Render(step.DetailText, step.Detail));
            if (step.Error is { } error)
            {
                var message = $"{UiText.Render(error.MessageText, error.Message)} [{error.Stage}/{error.Code}]";
                lines.Add(message);
                if (error.Stage.StartsWith("dll.", StringComparison.Ordinal) && error.Suggestion != null) lines.Add(UiText.Render(error.SuggestionText, error.Suggestion));
                if (logExecution && error.Stage.StartsWith("dll.", StringComparison.Ordinal)) AppendLog(message);
            }
            lines.Add("");
            if (logExecution) AppendLog(line + " " + UiText.Render(step.DetailText, step.Detail));
        }
        var renderedWarnings = result.WarningTexts.Count > 0
            ? result.WarningTexts.Select(text => UiText.Render(text)) : result.Warnings;
        foreach (var warning in renderedWarnings)
        {
            lines.Add(UiText.Get("App.MainForm_Workflow.LogReportNotice") + warning);
            if (logExecution) AppendLog(warning);
        }
        if (result.RestartRequired) lines.Add(UiText.Get("App.MainForm_Workflow.TheOfficialComponentsRequireARestartThe"));
        if (!result.Success) lines.Add(UiText.Get("App.MainForm_Workflow.EarlierSuccessfulStepsMayRemainAppliedFix"));
        return string.Join("\r\n", lines).TrimEnd();
    }

    private void MoveProtocol(DataGridViewRow row, int destination)
    {
        if (_isBusy || row.DataGridView != ProtocolsGrid || destination == row.Index
            || destination < 0 || destination >= ProtocolsGrid.Rows.Count) return;
        _updatingProtocols = true;
        try
        {
            // Keep the row count and scrollbar layout stable while reordering contents.
            var source = row.Index;
            var contents = ProtocolsGrid.Rows.Cast<DataGridViewRow>().Select(item => new
            {
                item.Tag,
                Cells = item.Cells.Cast<DataGridViewCell>().Select(cell => new
                {
                    cell.Value, cell.Tag, Style = cell.Style.Clone()
                }).ToArray()
            }).ToList();
            var moved = contents[source];
            contents.RemoveAt(source);
            contents.Insert(destination, moved);
            for (var index = Math.Min(source, destination); index <= Math.Max(source, destination); index++)
            {
                var target = ProtocolsGrid.Rows[index];
                target.Tag = contents[index].Tag;
                for (var column = 0; column < target.Cells.Count; column++)
                {
                    var cell = contents[index].Cells[column];
                    target.Cells[column].Value = cell.Value;
                    target.Cells[column].Tag = cell.Tag;
                    target.Cells[column].Style = cell.Style;
                }
            }
            ProtocolsGrid.CurrentCell = ProtocolsGrid.Rows[destination].Cells["ProtocolName"];
        }
        finally { _updatingProtocols = false; }
        MarkConfigurationDraft();
        UiBindings.Bind(ProtocolStatusLabel, "Text", () => UiText.Get("App.MainForm_Workflow.ProtocolPriorityChangedSelectedEntriesWillBe"));
    }

    private static void SetExamplePlaceholder(TextBox input, Func<string> example)
    {
        UiBindings.Bind(input, "PlaceholderText", () => input.Focused ? string.Empty : example());
        input.Enter += (_, _) => input.PlaceholderText = string.Empty;
        input.Leave += (_, _) => input.PlaceholderText = example();
        UiBindings.Bind(input, "AccessibleDescription", () => example() + UiText.Get("App.MainForm_Workflow.ExampleOnlyNeverSubmittedAutomatically"));
    }

    private static void SetTabDefault(TextBox input, string value)
    {
        string Hint() => UiText.Get("App.Connection.TabDefault", value);
        input.PlaceholderText = value;
        if (input.AccessibleDescription is null) UiBindings.Bind(input, "AccessibleDescription", Hint);

        bool CanComplete(Keys keys) => keys == Keys.Tab && input.Focused && !input.ReadOnly
            && input.TextLength == 0 && input.Parent is not DiscoveryComboBox { DroppedDown: true };

        input.PreviewKeyDown += (_, e) =>
        {
            if (CanComplete(e.KeyData)) e.IsInputKey = true;
        };
        input.KeyDown += (_, e) =>
        {
            if (!CanComplete(e.KeyData)) return;
            e.SuppressKeyPress = true;
            input.Text = value;
            input.SelectionStart = value.Length;
        };
    }

    public void SetOperationStage(string stage)
        => SetLocalizedOperationStage(() => stage);

    public void SetOperationStep(string step) =>
        _activeProgress?.Advance(step, previousFailed: step == "Verify" && _lastConfigurationRun is { Success: false });

    private void HandleTimeout(Task work)
    {
        var step = _activeProgress!.CurrentStep;
        var stage = _operationStage;
        if (_connectionOperation)
        {
            ShowProbeResult(ProbeErrorClassifier.ObservedFailure(ProbeStage.Timeout, "timeout",
                LocalizedText.Resource("App.Progress.ProbeTimeout", LocalizedText.Resource("App.Progress." + step)),
                _operationElapsed.Elapsed, BackendText.B("Probe.TimeoutCheck")));
        }
        else
        {
            _configurationFinishing = !work.IsCompleted;
            _configurationProgress.Tick(_operationElapsed.Elapsed);
            string TimeoutMessage() => UiText.Get("App.Progress.ApplyTimeout", stage());
            _configurationProgress.Detail(TimeoutMessage, expired: true);
            _activeProgress = null; // Keep the warning until the next plan or edit.
            AppendLog(TimeoutMessage());
        }
        _ = ObserveCancelledWorkAsync(work, _configurationFinishing && !_connectionOperation);
    }

    private async Task ObserveCancelledWorkAsync(Task work, bool finishingConfiguration)
    {
        // An installer or a rollback may still be finishing an in-flight change.
        try { await work; }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (!IsDisposed && !Disposing) AppendLog(UiText.Render(BackendText.FromException(ex)));
        }
        if (!finishingConfiguration || IsDisposed || Disposing) return;
        _configurationFinishing = false;
        ConfigureButton.Enabled = !_isBusy && _inspectionCompleted;
    }

    public void SetLocalizedOperationStage(Func<string> stage)
    {
        _operationStage = stage;
        _longWaitReported = false;
        if (_activeProgress == _configurationProgress) _activeProgress.Detail(stage);
        if (_isBusy) AppendLog(stage());
    }

    private void UpdateOperationStatus()
    {
        var elapsed = _operationElapsed.Elapsed;
        if (_activeProgress is not null)
        {
            _activeProgress.Tick(elapsed);
            return;
        }
        if (elapsed.TotalSeconds < 60 || _longWaitReported) return;
        _longWaitReported = true;
        var stage = _operationStage();
        AppendLog(UiText.Get("App.MainForm_Workflow.Elapsed", stage, $"{elapsed:mm\\:ss}") +
            (stage.Contains("OPC Core", StringComparison.Ordinal)
                ? UiText.Get("App.MainForm_Workflow.WindowsInstallerIsStillRunningCheckMSI")
                : UiText.Get("App.MainForm_Workflow.ThisIsTakingLongerThanExpectedCheck")));
    }
}
