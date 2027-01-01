using System.Reflection;
using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Configuration;
using DComEasy.Core.Connections;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckFontSurfaces()
    {
        const string family = "DComEasy Report Sans";
        var assembly = typeof(MainForm).Assembly;
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            UiText.Select(language);
            foreach (var (name, arguments) in new (string, object?[])[]
            {
                ("CloseChoiceDialog", [false, false]), ("CloseChoiceDialog", [true, false]),
                ("CloseChoiceDialog", [false, true]), ("StartupSplash", []),
                ("Reports.ReportExportDialog", [false]), ("Reports.ReportExportDialog", [true]),
                ("OpcRefreshIntervalDialog", [5]),
                ("SelectableMessageDialog", ["操作成功 / Completed 32", "提示 / Information", MessageBoxButtons.OK,
                    MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, false, null, 204]),
                ("SelectableMessageDialog", ["操作失败 / Failed 29\r\n完整错误 / Full error", "错误 / Error", MessageBoxButtons.OK,
                    MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, true, null, 204]),
                ("SelectableMessageDialog", ["是否继续 / Continue?", "确认 / Confirm", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2, true, null, 204])
            })
            {
                using var dialog = (Form)Activator.CreateInstance(assembly.GetType("DComEasy.App." + name)!,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, arguments, null)!;
                // Never call Show/ShowDialog: these dialogs intentionally focus
                // buttons when shown. Their handles can be checked while hidden.
                dialog.ShowInTaskbar = false;
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new Point(-32000, -32000);
                _ = dialog.Handle;
                foreach (var control in Descendants(dialog).Prepend(dialog))
                {
                    Check(control.Font.Name == family, $"{language}/{name}/{control.Name}: dialog uses bundled font");
                    if (control.ContextMenuStrip is { } menu) CheckMenuFonts(menu.Items, family);
                    if (control is RichTextBox text)
                    {
                        text.SelectAll();
                        Check(text.SelectedText == text.Text, "dialog message remains fully selectable");
                        Check(text.Rtf?.Contains(family, StringComparison.Ordinal) == true, "rich message text references the bundled font");
                    }
                }
            }
        }
        using var form = new NonActivatingMainForm
        {
            ShowInTaskbar = false, StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000), Size = new Size(1920, 1028)
        };
        form.Show();
        var components = Field<System.ComponentModel.IContainer>(form, "components");
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
            Field<TabControl>(form, "MainTabs").SelectedIndex = 1;
            Application.DoEvents();
            var confirmation = Descendants(form).Single(c => c.Name == "ConfigurationConfirmation");
            var confirmationText = Field<Label>(form, "_planHeading");
            Check(confirmation.Contains(confirmationText) && confirmationText.Visible,
                $"{language}: the plan heading must appear in the confirmation strip");
            var requiredHeight = TextRenderer.MeasureText(confirmationText.Text, confirmationText.Font,
                new Size(confirmationText.ClientSize.Width - confirmationText.Padding.Horizontal, int.MaxValue),
                TextFormatFlags.WordBreak).Height;
            Check(confirmationText.ClientSize.Height >= requiredHeight && !Descendants(confirmation).OfType<TextBox>().Any(),
                $"{language}: the plan heading must fit without a duplicate explanation");
            form.ShowPlan(new ConfigurationPlan(Guid.NewGuid(), DateTimeOffset.UtcNow, null!, null!,
                [new PlannedChange("DCOM", "权限 / Permissions", "待写入 / Pending", false)]));
            foreach (var success in new[] { true, false })
            {
                form.ShowUserStatus(success ? "验证成功 / Validated" : "验证失败 / Failed", false, success);
                form.ShowProbeResult(new ConnectionProbeResult(success, ProbeStage.DcomActivation, TimeSpan.FromSeconds(.2),
                    success ? null : "0x80070005", success ? "连接成功 / Connected" : "拒绝访问 / Access denied",
                    ErrorConfidence.Confirmed, "检查权限 / Check permissions"));
                foreach (var control in Descendants(form))
                    Check(control.Font.Name == family, $"{language}/{control.Name}: dynamic status retains bundled font");
            }
            var tips = components.Components.OfType<ToolTip>().ToArray();
            foreach (var input in Descendants(form).OfType<TextBoxBase>())
                Check(input.ContextMenuStrip is { Font.Name: family }, $"{input.Name}: text-edit menu uses the bundled font");
            foreach (var label in Descendants(form).OfType<Label>().Where(l => l.AutoEllipsis && l.Text.Length > 0))
                Check(tips.Any(t => t.OwnerDraw && t.GetToolTip(label) == label.Text),
                    $"{label.Name}: automatic truncated-label tooltip uses the bundled font and full current text");
            foreach (var grid in Descendants(form).OfType<DataGridView>())
                Check(!grid.ShowCellToolTips, $"{grid.Name}: do not use the OS-font automatic cell tooltip");
            foreach (var tree in Descendants(form).OfType<TreeView>())
            {
                var tooltip = FontSendMessage(tree.Handle, 0x1119 /* TVM_GETTOOLTIPS */, IntPtr.Zero, IntPtr.Zero);
                Check(tooltip != IntPtr.Zero, "tree tooltip font must be inspected on a real native tooltip handle");
                if (tooltip != IntPtr.Zero)
                    CheckNativeFont(FontSendMessage(tooltip, 0x0031, IntPtr.Zero, IntPtr.Zero), family, "tree tooltip");
            }
            using var late = new Label { AutoEllipsis = true, Text = "操作后的新内容 / New result", Size = new Size(80, 24) };
            form.Controls.Add(late);
            Check(tips.Any(t => t.OwnerDraw && t.GetToolTip(late) == late.Text), "controls added after initialization get the same tooltip font");
            late.Text = "更新后的完整内容 / Updated full result";
            Check(tips.Any(t => t.OwnerDraw && t.GetToolTip(late) == late.Text), "automatic tooltip follows updated result text");
            using var lateGrid = new FontTooltipGrid { Size = new Size(240, 100), AllowUserToAddRows = false };
            lateGrid.Columns.Add(new DataGridViewTextBoxColumn { Width = 50, HeaderText = "Value" });
            lateGrid.Rows.Add("完整的长结果 / A long complete result that cannot fit");
            form.Controls.Add(lateGrid);
            lateGrid.EnterCell();
            Check(tips.Any(t => t.OwnerDraw && t.GetToolTip(lateGrid) == Convert.ToString(lateGrid[0, 0].Value)),
                "truncated cell tooltip preserves the full displayed value");
            lateGrid[0, 0].ToolTipText = "完整错误和解决方法 / Full error and suggested fix";
            lateGrid.EnterCell();
            Check(tips.Any(t => t.OwnerDraw && t.GetToolTip(lateGrid) == lateGrid[0, 0].ToolTipText),
                "custom cell tooltip takes precedence over the displayed value");
            lateGrid.LeaveCell();
            Check(tips.All(t => string.IsNullOrEmpty(t.GetToolTip(lateGrid))), "leaving a cell clears stale tooltip content");
            lateGrid.Columns[0].HeaderText = "非常长的表头 / A long column header";
            lateGrid.EnterHeader();
            Check(tips.Any(t => t.OwnerDraw && t.GetToolTip(lateGrid) == lateGrid.Columns[0].HeaderText),
                "truncated header retains its full-text tooltip");
            using var edit = new TextBox { Text = "测试编辑 / Edit test" };
            form.Controls.Add(edit);
            var editMenu = edit.ContextMenuStrip!;
            Check(editMenu.Font.Name == family, "late-added input menu uses the bundled font");
            edit.SelectAll();
            RefreshEditMenu(editMenu);
            Check(editMenu.Items["EditCopy"]!.Enabled && editMenu.Items["EditCut"]!.Enabled, "selected editable text supports copy and cut");
            edit.UseSystemPasswordChar = true;
            RefreshEditMenu(editMenu);
            Check(!editMenu.Items["EditCopy"]!.Enabled && !editMenu.Items["EditCut"]!.Enabled, "masked passwords cannot be copied or cut");
            edit.UseSystemPasswordChar = false;
            edit.PasswordChar = '•';
            RefreshEditMenu(editMenu);
            Check(!editMenu.Items["EditCopy"]!.Enabled && !editMenu.Items["EditCut"]!.Enabled, "custom password masks also block copy and cut");
            edit.ReadOnly = true;
            RefreshEditMenu(editMenu);
            Check(!editMenu.Items["EditPaste"]!.Enabled && !editMenu.Items["EditDelete"]!.Enabled, "read-only input cannot be modified via the menu");
            edit.ReadOnly = false;
            edit.PasswordChar = '\0';
            edit.SelectAll();
            editMenu.Items["EditDelete"]!.PerformClick();
            Check(edit.Text.Length > 0, "disabled delete leaves read-only selection intact");
            RefreshEditMenu(editMenu);
            editMenu.Items["EditDelete"]!.PerformClick();
            Check(edit.Text.Length == 0, "delete edits the selected input without using the clipboard");
            Check(edit.CanUndo, "context-menu delete remains undoable");
            RefreshEditMenu(editMenu);
            editMenu.Items["EditUndo"]!.PerformClick();
            Check(edit.Text == "测试编辑 / Edit test", "undo restores the deleted selection");
            using var existingMenu = new ContextMenuStrip();
            using var customEdit = new TextBox { ContextMenuStrip = existingMenu };
            form.Controls.Add(customEdit);
            Check(ReferenceEquals(customEdit.ContextMenuStrip, existingMenu), "existing business context menus are never replaced");
        }
        form.Hide();
        CheckPdfReport();
    }

    private sealed class FontTooltipGrid : DataGridView
    {
        internal void EnterCell() => OnCellMouseEnter(new DataGridViewCellEventArgs(0, 0));
        internal void EnterHeader() => OnCellMouseEnter(new DataGridViewCellEventArgs(0, -1));
        internal void LeaveCell() => OnCellMouseLeave(new DataGridViewCellEventArgs(0, 0));
    }

    private static void RefreshEditMenu(ContextMenuStrip menu) => typeof(ToolStripDropDown)
        .GetMethod("OnOpening", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(menu, [new System.ComponentModel.CancelEventArgs()]);
}
