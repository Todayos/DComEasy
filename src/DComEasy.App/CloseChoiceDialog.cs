using DComEasy.Core.Localization;
namespace DComEasy.App;

internal sealed class CloseChoiceDialog : RoundedDialog
{
    internal CloseAction Action { get; private set; } = CloseAction.Ask;
    internal bool Remember => _remember.Checked;
    private readonly CheckBox _remember;
    private readonly System.ComponentModel.IContainer _dialogComponents = new System.ComponentModel.Container();
    private readonly ThemedToolTip _rememberToolTip;

    internal CloseChoiceDialog(bool busy, bool hasDraft = false)
    {
        UiBindings.Bind(this, "Text", () => UiText.Get("App.CloseChoiceDialog.CloseDComEasy"));
        Font = UiTheme.BodyFont();
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(520, 260);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = ShowInTaskbar = ShowIcon = false;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        NativeWindowTheme.ApplyTitleBar(this);

        var header = new DialogHeader(UiText.Get("App.CloseChoiceDialog.WhatShouldHappenWhenYouCloseThe"),
            hasDraft || busy ? AppIcon.Warning : AppIcon.Question);
        var content = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var description = UiBindings.Bind(new Label
        {
            Text = busy
                ? UiText.Get("App.CloseChoiceDialog.AnOperationIsStillRunningMinimizeTo")
                : hasDraft
                    ? UiText.Get("App.CloseChoiceDialog.ThereAreUnappliedConfigurationChangesMinimizeTo")
                : UiText.Get("App.CloseChoiceDialog.MinimizeToKeepTheAppInThe"),
            AutoSize = true, MaximumSize = new Size(488, 0), Anchor = AnchorStyles.Left | AnchorStyles.Top,
            Font = UiTheme.CreateFont(10F, FontStyle.Regular), ForeColor = UiTheme.Text, Margin = Padding.Empty
        }, "Text", () => busy
                ? UiText.Get("App.CloseChoiceDialog.AnOperationIsStillRunningMinimizeTo")
                : hasDraft
                    ? UiText.Get("App.CloseChoiceDialog.ThereAreUnappliedConfigurationChangesMinimizeTo")
                : UiText.Get("App.CloseChoiceDialog.MinimizeToKeepTheAppInThe"));
        content.Controls.Add(description, 0, 0);
        _remember = UiBindings.Bind(new CheckBox
        {
            Text = UiText.Get("App.CloseChoiceDialog.RememberMyChoice"), AutoSize = true,
            ForeColor = UiTheme.MutedText, MinimumSize = new Size(0, 24),
            Margin = new Padding(0, 10, 0, 0), Anchor = AnchorStyles.Left | AnchorStyles.Top
        }, "Text", () => UiText.Get("App.CloseChoiceDialog.RememberMyChoice"));
        _rememberToolTip = new ThemedToolTip(_dialogComponents);
        UiBindings.BindAction(_remember, "ResetHint", () => _rememberToolTip.SetToolTip(_remember, UiText.Get("App.CloseChoiceDialog.ResetRememberedChoiceHint")));
        UiBindings.Bind(_remember, "AccessibleDescription", () => UiText.Get("App.CloseChoiceDialog.ResetRememberedChoiceHint"));
        content.Controls.Add(_remember, 0, 1);
        var minimize = Button(UiText.Get("App.CloseChoiceDialog.MinimizeToTray"), CloseAction.MinimizeToTray, true);
        var exit = Button(hasDraft ? UiText.Get("App.CloseChoiceDialog.DiscardAndExit") : UiText.Get("App.CloseChoiceDialog.Exit"), CloseAction.Exit, false, destructive: hasDraft);
        exit.Enabled = !busy;
        SetDialogContent(header, content, new DialogFooter(minimize, exit));
        ClientSize = new Size(560 + Padding.Horizontal, DialogHeader.BarHeight + DialogFooter.BarHeight
            + 2 * CardInset.Vertical + description.GetPreferredSize(new Size(488, 0)).Height
            + _remember.Margin.Vertical + _remember.GetPreferredSize(Size.Empty).Height + Padding.Vertical);
        AcceptButton = minimize;
        Shown += (_, _) => minimize.Focus();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _dialogComponents.Dispose();
        base.Dispose(disposing);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private Button Button(string text, CloseAction action, bool primary, bool destructive = false)
    {
        var button = new ThemedButton { Text = text };
        UiTheme.StyleButton(button, primary, destructive);
        if (primary) button.Kind = ThemedButtonKind.DialogPrimary;
        button.CornerRadius = 8;
        button.Click += (_, _) => { Action = action; DialogResult = DialogResult.OK; };
        return button;
    }
}
