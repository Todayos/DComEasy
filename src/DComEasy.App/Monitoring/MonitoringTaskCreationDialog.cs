using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

internal sealed class MonitoringTaskCreationDialog : RoundedDialog
{
    private readonly TextBox _name = MainForm.InputTextBox();
    private readonly MonitoringTaskDraft _draft;
    internal MonitoringTaskDraft? Definition { get; private set; }

    internal MonitoringTaskCreationDialog(MonitoringTaskDraft? pointSeed = null)
    {
        _draft = new MonitoringTaskDraft(pointSeed?.TaskId ?? Guid.NewGuid(), pointSeed?.Name ?? "",
            pointSeed?.Points.ToArray() ?? [], 1, null, 30, 30, "",
            pointSeed?.CreatedAtUtc ?? DateTimeOffset.UtcNow, pointSeed?.PointSourceServer);
        Text = MonitoringUi.Text("新建监测任务");
        AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(560, 240); MinimumSize = new Size(480, 240);
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent; Font = UiTheme.BodyFont(); BackColor = UiTheme.Window;
        _name.Text = _draft.Name;
        var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        fields.Controls.Add(MonitoringUi.Caption(new Label { Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.MutedText }, "任务名称"), 0, 0);
        fields.Controls.Add(MainForm.InputShell(_name), 1, 0);
        var create = MainForm.ActionButton(() => MonitoringUi.Text("保存"), primary: true);
        var cancel = MonitoringUi.Button("取消"); cancel.DialogResult = DialogResult.Cancel;
        create.Click += (_, _) => Save();
        SetDialogContent(new DialogHeader(Text, AppIcon.Plus), fields, new DialogFooter(create, cancel));
        AcceptButton = create; CancelButton = cancel;
    }

    private void Save() => MonitoringUi.Try(this, () =>
    {
        var draft = _draft with { Name = _name.Text.Trim() };
        MonitoringValidation.ValidateDraft(draft, []);
        Definition = draft; DialogResult = DialogResult.OK;
    });
}
