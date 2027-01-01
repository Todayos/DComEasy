using DComEasy.Core.Configuration;
using DComEasy.Core.Dcom;
using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private CheckBox _includeTemplatePassword = null!;

    private sealed record ConfigurationTemplateUiSnapshot(
        string UserName,
        string Password,
        int AuthenticationIndex,
        IReadOnlyList<(string Code, bool Selected)> Protocols,
        IReadOnlyList<IReadOnlyDictionary<string, bool>> Permissions,
        EnvironmentRepair Repairs,
        bool ImportedTemplateActive,
        bool HasDraft)
    {
        public override string ToString() => nameof(ConfigurationTemplateUiSnapshot);
    }

    public bool ImportedConfigurationTemplateActive { get; private set; }

    public ConfigurationTemplate CaptureConfigurationTemplateDraft(
        DateTimeOffset createdAtUtc,
        string createdByVersion)
    {
        var authentication = AuthenticationLevelComboBox.SelectedIndex < 0
            ? DcomAuthenticationLevelChoice.KeepCurrent
            : (DcomAuthenticationLevelChoice)(AuthenticationLevelComboBox.SelectedIndex + 1);
        var protocols = SelectedProtocolCodes();
        var protocolMode = ProtocolsGrid.Rows.Count == 0
            ? ConfigurationProtocolMode.KeepCurrent
            : ConfigurationProtocolMode.Replace;
        var permissions = PermissionsGrid.Rows.Cast<DataGridViewRow>()
            .Select(row =>
            {
                var definition = (DcomPermissionGridRowDefinition)row.Tag!;
                var rights = DcomPermissionGridLayout.ApplicableColumns(definition.Area)
                    .Aggregate(DcomRights.None, (current, column) =>
                        Checked(row, column) ? current | PermissionRight(column) : current);
                return new ConfigurationTemplatePermission(
                    definition.PrincipalKey,
                    DcomPermissionGridLayout.AclKind(definition.Area, definition.Scope),
                    rights);
            })
            .ToArray();

        return ConfigurationTemplateDraftMapper.Create(
            UserNameTextBox.Text.Trim(),
            _includeTemplatePassword.Checked ? PasswordTextBox.Text : null,
            authentication,
            protocolMode,
            protocols,
            permissions,
            IncludeEnvironmentRepairs,
            createdAtUtc,
            createdByVersion) with { SelectedRepairs = IncludeEnvironmentRepairs ? SelectedRepairs : null };
    }

    public void ApplyConfigurationTemplateDraft(ConfigurationTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var validation = ConfigurationTemplateSchema.Validate(template);
        if (!validation.IsSuccess)
            throw new ArgumentException(validation.Error!.Message, nameof(template));

        var permissionMap = template.Permissions.ToDictionary(
            permission => (permission.PrincipalKey, permission.Kind));
        var authenticationIndex = template.BasicConfiguration.AuthenticationLevel
            == DcomAuthenticationLevelChoice.KeepCurrent
            ? -1
            : (int)template.BasicConfiguration.AuthenticationLevel - 1;
        var snapshot = CaptureTemplateUiSnapshot();

        _applyingInspection = true;
        try
        {
            UserNameTextBox.Text = template.Credential.UserName;
            _includeTemplatePassword.Checked = false;
            SetPasswordVisibility(false);
            PasswordTextBox.Text = template.Credential.Password ?? string.Empty;
            AuthenticationLevelComboBox.SelectedIndex = authenticationIndex;
            ShowProtocols(template.BasicConfiguration.ProtocolMode == ConfigurationProtocolMode.Replace
                ? template.BasicConfiguration.Protocols : null);

            foreach (DataGridViewRow row in PermissionsGrid.Rows)
            {
                var definition = (DcomPermissionGridRowDefinition)row.Tag!;
                var kind = DcomPermissionGridLayout.AclKind(definition.Area, definition.Scope);
                var rights = permissionMap[(definition.PrincipalKey, kind)].Rights;
                foreach (var column in DcomPermissionGridLayout.ApplicableColumns(definition.Area))
                {
                    row.Cells[column].Value = rights.HasFlag(PermissionRight(column));
                    StyleEditablePermissionCell(row.Cells[column]);
                }
            }

            ApplyRepairSelection(template.SelectedRepairs ??
                (template.IncludeEnvironmentRepairs ? EnvironmentRepair.All : EnvironmentRepair.None));
            ImportedConfigurationTemplateActive = true;
            _hasConfigurationDraft = true;
            _previewChanges = null;
            _lastConfigurationRun = null;
            _importedDraft = (template.CreatedByVersion, template.CreatedAtUtc);
            _planGuide.SetTopic(null);
            _showConfigurationChanges();
            RenderConfigurationSummary();
        }
        catch
        {
            RestoreTemplateUiSnapshot(snapshot);
            throw;
        }
        finally
        {
            _applyingInspection = false;
        }

        _presenter.InvalidateConfiguration();
        _presenter.InvalidateConfigurationPlan();
    }

    public void FocusCredentialCorrection(string userName)
    {
        UserNameTextBox.Text = userName;
        PasswordTextBox.Focus();
        PasswordTextBox.SelectAll();
    }

    private ConfigurationTemplateUiSnapshot CaptureTemplateUiSnapshot() => new(
        UserNameTextBox.Text,
        PasswordTextBox.Text,
        AuthenticationLevelComboBox.SelectedIndex,
        ProtocolsGrid.Rows.Cast<DataGridViewRow>()
            .Select(row => (
                Convert.ToString(row.Cells["ProtocolCode"].Value) ?? string.Empty,
                row.Cells["ProtocolSelected"].Value is true))
            .ToArray(),
        PermissionsGrid.Rows.Cast<DataGridViewRow>()
            .Select(row => (IReadOnlyDictionary<string, bool>)
                DcomPermissionGridLayout.ApplicableColumns(
                        ((DcomPermissionGridRowDefinition)row.Tag!).Area)
                    .ToDictionary(column => column, column => Checked(row, column)))
            .ToArray(),
        SelectedRepairs,
        ImportedConfigurationTemplateActive,
        _hasConfigurationDraft);

    private void RestoreTemplateUiSnapshot(ConfigurationTemplateUiSnapshot snapshot)
    {
        UserNameTextBox.Text = snapshot.UserName;
        PasswordTextBox.Text = snapshot.Password;
        AuthenticationLevelComboBox.SelectedIndex = snapshot.AuthenticationIndex;
        ShowProtocols(snapshot.Protocols.Count == 0 ? null :
            snapshot.Protocols.Where(protocol => protocol.Selected).Select(protocol => protocol.Code).ToArray());
        for (var index = 0; index < PermissionsGrid.Rows.Count; index++)
        {
            foreach (var (column, selected) in snapshot.Permissions[index])
                PermissionsGrid.Rows[index].Cells[column].Value = selected;
        }

        ApplyRepairSelection(snapshot.Repairs);
        ImportedConfigurationTemplateActive = snapshot.ImportedTemplateActive;
        _hasConfigurationDraft = snapshot.HasDraft;
    }

    private async Task ExportConfigurationTemplateAsync(CancellationToken token)
    {
        using var fileDialog = new SaveFileDialog
        {
            AddExtension = true,
            DefaultExt = "dc",
            FileName = "DComEasy-config.dc",
            Filter = UiText.Get("App.Template.FileFilter") + "|*.dc",
            OverwritePrompt = true,
            Title = UiText.Get("App.Template.ExportTitle")
        };
        if (fileDialog.ShowDialog(this) != DialogResult.OK)
        {
            _includeTemplatePassword.Checked = false;
            return;
        }

        ConfigurationTemplate template;
        try
        {
            template = CaptureConfigurationTemplateDraft(
                DateTimeOffset.UtcNow,
                AppVersion.Display);
        }
        catch (ArgumentException exception)
        {
            ShowError(new DComEasy.Core.Common.OperationError(
                "configuration-template",
                "draft-invalid",
                DComEasy.Core.Common.BackendText.FromException(exception),
                DComEasy.Core.Common.ErrorConfidence.Confirmed));
            return;
        }
        finally
        {
            _includeTemplatePassword.Checked = false;
        }

        var result = await Task.Run(
            () => _configurationTemplateWorkflow.ExportAsync(
                fileDialog.FileName,
                template,
                token,
                includePassword: template.Credential.Password is not null),
            token).ConfigureAwait(true);
        if (!result.IsSuccess)
        {
            ShowError(result.Error!);
            return;
        }

        AppendLog(UiText.Get("App.Template.ExportSucceeded", fileDialog.FileName));
        SelectableMessageDialog.Show(
            this,
            UiText.Get("App.Template.ExportSucceeded", fileDialog.FileName),
            UiText.Get("App.Template.ExportTitle"),
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private async Task ImportConfigurationTemplateAsync(CancellationToken token)
    {
        using var fileDialog = new OpenFileDialog
        {
            CheckFileExists = true,
            DefaultExt = "dc",
            Filter = UiText.Get("App.Template.FileFilter") + "|*.dc",
            Multiselect = false,
            Title = UiText.Get("App.Template.ImportTitle")
        };
        if (fileDialog.ShowDialog(this) != DialogResult.OK) return;

        var result = await Task.Run(
            () => _configurationTemplateWorkflow.ImportAsync(
                fileDialog.FileName,
                token),
            token).ConfigureAwait(true);
        if (!result.IsSuccess)
        {
            ShowError(result.Error!);
            return;
        }

        ApplyConfigurationTemplateDraft(result.Value!);
        AppendLog(UiText.Get("App.Template.ImportSucceeded", fileDialog.FileName));
    }
}
