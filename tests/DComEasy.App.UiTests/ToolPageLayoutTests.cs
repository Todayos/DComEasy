using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Dcom;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;

internal static partial class Program
{
    private static void CheckToolPageLayout(string? screenshots = null)
    {
        var offscreenCapture = !string.IsNullOrWhiteSpace(screenshots);
        using MainForm form = offscreenCapture
            ? new NonActivatingMainForm()
            : new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(), networkTools: new FakeNetworkTools { ReferenceResults = true },
                connectionLogPreferencePath: Path.Combine(Path.GetTempPath(), "DComEasy.UiLayout.log-height"),
                languagePreferencePath: Path.Combine(Path.GetTempPath(), "DComEasy.UiLayout.language"));
        if (offscreenCapture)
        {
            form.ShowInTaskbar = false;
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-32000, -32000);
        }
        UiText.Select("zh-CN");
        form.Show();
        if (!offscreenCapture)
        {
            form.WindowState = FormWindowState.Maximized;
            Application.DoEvents();
            var maximizedWorkArea = Screen.FromControl(form).WorkingArea;
            Check(Math.Abs(form.Bounds.Left - maximizedWorkArea.Left) <= 1
                  && Math.Abs(form.Bounds.Top - maximizedWorkArea.Top) <= 1
                  && Math.Abs(form.Bounds.Width - maximizedWorkArea.Width) <= 1
                  && Math.Abs(form.Bounds.Height - maximizedWorkArea.Height) <= 1,
                $"the borderless main window must maximize inside the Windows working area " +
                $"(window={form.Bounds}; workArea={maximizedWorkArea})");
            form.WindowState = FormWindowState.Normal;
        }
        form.Size = new Size(1672, 941);
        Application.DoEvents();
        CheckCloseHoverAffectsOnlyCloseGlyph(form);
        var tabs = Field<TabControl>(form, "MainTabs");
        var formBounds = form.RectangleToScreen(form.ClientRectangle);
        for (var page = 0; page < tabs.TabCount; page++)
        {
            tabs.SelectedIndex = page;
            Application.DoEvents();
            var dragPoint = form.PointToScreen(new Point(500, 20));
            var packedDragPoint = (IntPtr)((dragPoint.Y << 16) | (dragPoint.X & 0xffff));
            Control dragTarget = form;
            while (dragTarget.GetChildAtPoint(dragTarget.PointToClient(dragPoint)) is { } child)
                dragTarget = child;
            for (var control = dragTarget; control != form && control is not null; control = control.Parent)
                Check((int)SendGridMouseMessage(control.Handle, 0x0084, IntPtr.Zero, packedDragPoint) == -1,
                    $"page {page}: header child {control.GetType().Name} must pass title-bar hit testing to its parent");
            Check((int)SendGridMouseMessage(form.Handle, 0x0084, IntPtr.Zero, packedDragPoint) == 2,
                $"page {page}: top blank area must be a native caption drag target");
            var pageRoot = tabs.SelectedTab!.Controls.Cast<Control>().Single();
            var rootBounds = pageRoot.RectangleToScreen(pageRoot.ClientRectangle);
            Check(formBounds.Contains(rootBounds),
                $"1672x941: page {page} root must remain fully inside the visible window " +
                $"(window={formBounds}, root={rootBounds}, tabDisplay={tabs.RectangleToScreen(tabs.DisplayRectangle)})");
        }
        tabs.SelectedIndex = 0;
        Application.DoEvents();
        Check(!Descendants(form).Any(control => control.Font.Name is "Segoe Fluent Icons" or "Segoe MDL2 Assets"),
            "the UI must not depend on Windows-installed icon fonts");
        Check(!Field<Label>(form, "_reportSuccessLabel").Visible,
            "report feedback should be hidden until a report has been exported");
        var logSplit = Field<SplitContainer>(form, "_logSplit");
        Check(logSplit.Panel2.Height <= 1,
            $"the collapsed activity footer must not add a control absent from the design (actual={logSplit.Panel2.Height})");
        Check(Descendants(tabs.SelectedTab!).Any(control => control.Name == "InspectionExplanation"),
            "the diagnosis page must include the bottom diagnostic explanation strip from the design");
        Check(Enumerable.Range(1, 4).All(index =>
                Descendants(tabs.SelectedTab!).Any(control => control.Name == $"InspectionLegend{index}")),
            "the diagnosis explanation strip must include all four status legend groups from the design");
        var initialPermissions = Field<DataGridView>(form, "PermissionsGrid");
        Check(initialPermissions.GetType().Name == "EditableDcomPermissionGrid",
            "only the execution page must use the editable DCOM permission grid variant");
        var initialEditablePermissionCells = initialPermissions.Rows.Cast<DataGridViewRow>()
            .SelectMany(row => new[]
            {
                "LocalAccess", "RemoteAccess", "LocalLaunch", "RemoteLaunch",
                "LocalActivation", "RemoteActivation"
            }.Select(column => row.Cells[column]))
            .OfType<DataGridViewCheckBoxCell>()
            .Where(cell => !cell.ReadOnly)
            .ToArray();
        Check(initialPermissions.CurrentCell is null
              && initialPermissions.SelectedCells.Count == 0
              && initialEditablePermissionCells.All(cell =>
                  cell.Style.BackColor == Color.White
                  && cell.Style.SelectionBackColor == Color.White
                  && cell.Style.SelectionForeColor == Color.FromArgb(15, 29, 55)),
            "the configuration permission grid must use its final neutral styling before the first inspection");
        tabs.SelectedIndex = 1;
        Application.DoEvents();
        CheckGridPaintPreservesGraphicsState(initialPermissions);
        CheckMergedInteriorsAreUnlined(initialPermissions, "PermissionArea", "PermissionScope");
        initialPermissions.CurrentCell = initialPermissions.Rows[0].Cells["LocalLaunch"];
        initialPermissions.CurrentCell.Selected = true;
        initialPermissions.Invalidate();
        initialPermissions.Update();
        CheckVisibleGridLinesUseThemeColor(initialPermissions, "Principal");
        initialPermissions.ClearSelection();
        initialPermissions.CurrentCell = null;
        if (offscreenCapture)
        {
            Directory.CreateDirectory(screenshots!);
            using var initialImage = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(initialImage, new Rectangle(Point.Empty, form.Size));
            initialImage.Save(Path.Combine(screenshots!, "zh-CN-1672-configuration-before-inspection.png"));
            CaptureExecutionRepaint(form, initialPermissions, screenshots!, "before-inspection");
        }
        tabs.SelectedIndex = 0;
        Application.DoEvents();
        Check(Descendants(tabs.SelectedTab!).OfType<Label>().Any(label =>
                  label.Text == UiText.Get("App.Inspection.PendingConclusion"))
              && !Field<Label>(form, "_inspectionDetailStatusLabel").Visible,
            "the initial conclusion should show the pending title alone");
        var completePermissions = CompletePermissionMatrix();
        var inspectionSnapshot = Snapshot() with
        {
            DcomConfigurationPermissions = completePermissions,
            DcomRolePermissions = completePermissions,
            DcomProtocols =
            [
                new("ncacn_ip_tcp", "面向连接的 TCP/IP", true),
                new("ncacn_http", "RPC over HTTP", false),
                new("ncacn_np", "命名管道", false),
                new("ncadg_ip_udp", "UDP/IP 数据报", false)
            ]
        };
        form.ShowInspection(inspectionSnapshot);
        Application.DoEvents();
        var summaryStrip = Descendants(tabs.SelectedTab!).Single(control => control.GetType().Name == "InspectionSummaryStrip");
        var metricBoundsMethod = summaryStrip.GetType().GetMethod("MetricBounds",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        var textRowsMethod = summaryStrip.GetType().GetMethod("TextRows",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var summaryTextFlagsField = summaryStrip.GetType().GetField("SummaryTextFlags",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        Check(metricBoundsMethod is not null,
            "the diagnosis summary must distribute all five metrics across the complete card width");
        var metricBounds = metricBoundsMethod is null
            ? Array.Empty<Rectangle>()
            : (Rectangle[])metricBoundsMethod.Invoke(null, [summaryStrip.ClientSize])!;
        Check(metricBounds.Length == 5 && metricBounds[0].Left <= 20
              && metricBounds[^1].Right >= summaryStrip.ClientSize.Width - 20
              && metricBounds.All(bounds => bounds.Width >= summaryStrip.ClientSize.Width * .14F),
            $"diagnosis summary metrics must span the card using the design proportions (size={summaryStrip.ClientSize}; slots={string.Join(", ", metricBounds.AsEnumerable())})");
        using var summaryGraphics = summaryStrip.CreateGraphics();
        using var summaryLabelFont = new Font(summaryStrip.Font.FontFamily, 9.25F, FontStyle.Bold);
        var summaryRows = metricBounds.Select(bounds => textRowsMethod is null
                ? (Label: Rectangle.Empty, Value: Rectangle.Empty)
                : ((Rectangle Label, Rectangle Value))textRowsMethod.Invoke(summaryStrip,
                    [summaryGraphics, bounds, bounds.X + 38, summaryLabelFont])!)
            .ToArray();
        Check(textRowsMethod is not null && summaryRows.Length == 5
              && summaryRows.All(rows => rows.Label.Top >= 8
                                         && rows.Label.Bottom <= rows.Value.Top
                                         && rows.Value.Bottom <= summaryStrip.ClientSize.Height - 8
                                         && rows.Value.Bottom - rows.Label.Top <= summaryStrip.Font.Height + summaryLabelFont.Height + 12),
            $"all five diagnosis summary metrics must use unclipped label-over-value rows " +
            $"(height={summaryStrip.ClientSize.Height}; rows={string.Join(", ", summaryRows.Select(rows => $"{rows.Label}/{rows.Value}"))})");
        var summaryTextFlags = summaryTextFlagsField is null
            ? 0 : Convert.ToInt32(summaryTextFlagsField.GetRawConstantValue());
        Check((summaryTextFlags & (int)TextFormatFlags.SingleLine) != 0,
            "diagnosis summary labels such as Total must remain single-line like the other metrics");
        var inspectionGrid = Field<DataGridView>(form, "InspectionGrid");
        Check(!inspectionGrid.RowHeadersVisible
              && inspectionGrid.Columns.Cast<DataGridViewColumn>().Where(column => column.Visible)
                  .Select(column => column.Name).SequenceEqual([
                      "InspectionName", "InspectionValue", "InspectionRequired", "InspectionStatus", "InspectionDetail"
                  ]) && inspectionGrid.SelectedRows.Count == 0 && inspectionGrid.CurrentCell is null
              && inspectionGrid.Rows.Cast<DataGridViewRow>().All(row => row.DefaultCellStyle.BackColor == Color.White),
            "the basic overview must start directly with the five design columns and no leading gutter");
        var roleGrid = Field<DataGridView>(form, "DcomRolePermissionsGrid");
        Check(roleGrid.GetType().Name == "MergedCellsDataGridView",
            "the diagnosis DCOM permissions table must remain on its existing read-only grid implementation");
        CheckMergedInteriorsAreUnlined(initialPermissions, "PermissionArea", "PermissionScope");
        CheckMergedInteriorsAreUnlined(roleGrid, "RoleArea", "RoleScope");
        initialPermissions.CurrentCell = initialPermissions.Rows[0].Cells["LocalLaunch"];
        initialPermissions.CurrentCell.Selected = true;
        initialPermissions.Invalidate();
        initialPermissions.Update();
        CheckVisibleGridLinesUseThemeColor(initialPermissions, "Principal");
        initialPermissions.ClearSelection();
        initialPermissions.CurrentCell = null;
        if (offscreenCapture)
            CaptureExecutionRepaint(form, initialPermissions, screenshots!, "after-inspection");
        Check(initialPermissions.RowTemplate.Height == roleGrid.RowTemplate.Height
              && initialPermissions.RowTemplate.MinimumHeight == roleGrid.RowTemplate.MinimumHeight
              && initialPermissions.ColumnHeadersHeight == roleGrid.ColumnHeadersHeight
              && initialPermissions.GridColor == roleGrid.GridColor
              && initialPermissions.DefaultCellStyle.Font!.FontFamily.Name == roleGrid.DefaultCellStyle.Font!.FontFamily.Name
              && initialPermissions.DefaultCellStyle.Font.Size == roleGrid.DefaultCellStyle.Font.Size
              && initialPermissions.DefaultCellStyle.Font.Style == roleGrid.DefaultCellStyle.Font.Style
              && initialPermissions.ColumnHeadersDefaultCellStyle.Font!.Size == roleGrid.ColumnHeadersDefaultCellStyle.Font!.Size
              && initialPermissions.ColumnHeadersDefaultCellStyle.Font.Style == roleGrid.ColumnHeadersDefaultCellStyle.Font.Style,
            "configuration and diagnosis DCOM permission tables must share the same visual metrics and theme tokens");
        var inspectionScrollBar = Descendants(tabs.SelectedTab!)
            .Single(control => control.Name == "InspectionGridSlimScrollBar");
        var roleScrollBar = Descendants(tabs.SelectedTab!)
            .Single(control => control.Name == "DcomRolePermissionsGridSlimScrollBar");
        Check(inspectionScrollBar.Width <= 12 && roleScrollBar.Width <= 12
              && inspectionGrid.ScrollBars is ScrollBars.None or ScrollBars.Horizontal
              && roleGrid.ScrollBars is ScrollBars.None or ScrollBars.Horizontal,
            "diagnosis tables must use the same shared slim vertical scrollbar host as configuration tables");
        Check(inspectionGrid.Parent?.Parent is Panel { Padding.All: 1 } inspectionOutline
              && inspectionOutline.BackColor == Color.FromArgb(217, 228, 245),
            "the basic overview table must use the shared one-pixel grid outline on every edge");
        Check(Math.Abs(inspectionGrid.DefaultCellStyle.Font!.SizeInPoints - 9.25F) < .01F
              && Math.Abs(inspectionGrid.ColumnHeadersDefaultCellStyle.Font!.SizeInPoints - 9.25F) < .01F
              && Math.Abs(roleGrid.DefaultCellStyle.Font!.SizeInPoints - 9.25F) < .01F
              && Math.Abs(roleGrid.ColumnHeadersDefaultCellStyle.Font!.SizeInPoints - 9.25F) < .01F,
            $"diagnosis tables must use the shared 12.33 DIP grid size with a matching semibold header size " +
            $"(basic={inspectionGrid.DefaultCellStyle.Font!.SizeInPoints}/{inspectionGrid.ColumnHeadersDefaultCellStyle.Font!.SizeInPoints}; " +
            $"roles={roleGrid.DefaultCellStyle.Font!.SizeInPoints}/{roleGrid.ColumnHeadersDefaultCellStyle.Font!.SizeInPoints})");
        Check(roleGrid.Columns["RoleArea"]!.Visible && roleGrid.Columns["RoleScope"]!.Visible
              && roleGrid.Columns.Cast<DataGridViewColumn>().Where(column => column.Visible).Take(3)
                  .Select(column => column.Name).SequenceEqual(["RoleArea", "RoleScope", "RolePrincipal"])
              && roleGrid.Columns["RoleArea"]!.HeaderText == UiText.Get("App.MainForm_Designer.PermissionType")
              && roleGrid.Columns["RoleScope"]!.HeaderText == UiText.Get("App.MainForm_Designer.Settings")
              && roleGrid.Rows.Cast<DataGridViewRow>().Select(row => Convert.ToString(row.Cells["RoleArea"].Value) ?? string.Empty)
                  .All(value => !value.Contains("(2)", StringComparison.Ordinal)
                                && !value.Contains("（2）", StringComparison.Ordinal))
              && !string.IsNullOrWhiteSpace(Convert.ToString(roleGrid.Rows[0].Cells["RoleScope"].Value)),
            "the DCOM permissions table must show area, restriction/default subgroup, then principal hierarchy");
        var permissionStateCells = roleGrid.Rows.Cast<DataGridViewRow>()
            .SelectMany(row => new[]
            {
                "RoleLocalAccess", "RoleRemoteAccess", "RoleLocalLaunch", "RoleRemoteLaunch",
                "RoleLocalActivation", "RoleRemoteActivation"
            }.Select(column => row.Cells[column]))
            .ToArray();
        Check(permissionStateCells.Where(cell => Convert.ToString(cell.Value) == "✓")
                  .All(cell => cell.Style.BackColor == Color.White
                               && cell.Style.ForeColor == Color.FromArgb(12, 153, 75))
              && permissionStateCells.Where(cell => Convert.ToString(cell.Value) == "×")
                  .All(cell => cell.Style.BackColor == Color.White
                               && cell.Style.ForeColor == Color.FromArgb(205, 106, 0))
              && permissionStateCells.Where(cell => Convert.ToString(cell.Value) == "—")
                  .All(cell => cell.Style.BackColor == Color.White
                               && cell.Style.ForeColor == Color.FromArgb(91, 112, 145)),
            "permission states must match the design: green checked circles, amber attention circles, and gray dashes on white cells");
        Check(!Descendants(tabs.SelectedTab!).Any(control => control.Name == "InspectionPermissionLegend"),
            "the permission table must not duplicate the complete status explanation shown at the bottom of the page");
        var conclusionMetrics = Descendants(tabs.SelectedTab!).SingleOrDefault(control => control.Name == "InspectionConclusionMetrics");
        var suggestedActions = Descendants(tabs.SelectedTab!).SingleOrDefault(control => control.Name == "InspectionSuggestedActions");
        var quickHelp = Descendants(tabs.SelectedTab!).SingleOrDefault(control => control.Name == "InspectionQuickHelp");
        var suggestedBody = Descendants(tabs.SelectedTab!)
            .Single(control => control.Name == "InspectionSuggestedActionsBody");
        var suggestedParagraphs = suggestedBody.Controls.OfType<Label>().ToArray();
        Check(suggestedParagraphs.Length == 3
              && suggestedParagraphs.Select((paragraph, index) =>
                      paragraph.Text.TrimStart().StartsWith($"{index + 1}."))
                  .All(numbered => numbered)
              && suggestedParagraphs.SkipLast(1).All(paragraph =>
                  paragraph.Margin.Bottom >= TextRenderer.MeasureText("示例", paragraph.Font).Height / 2),
            "the three suggested actions must render as separate numbered paragraphs with half-line spacing");
        var quickHelpIcon = Descendants(quickHelp!).SingleOrDefault(IsBundledIcon);
        Check(quickHelpIcon is not null && BundledIconSize(quickHelpIcon) >= 16
              && BundledIconName(quickHelpIcon) == "Question",
            "quick help must use the bundled question-circle icon");
        var conclusionTitle = Descendants(tabs.SelectedTab!).OfType<Label>()
            .Single(label => label.Text == UiText.Get("App.Inspection.Conclusion"));
        var conclusionIcon = conclusionTitle.Parent!.Controls.Cast<Control>().Single(IsBundledIcon);
        var iconCenter = conclusionIcon.Top + conclusionIcon.Height / 2;
        var titleCenter = conclusionTitle.Top + conclusionTitle.Height / 2;
        Check(BundledIconName(conclusionIcon) == "Check" && Math.Abs(iconCenter - titleCenter) <= 1,
            $"the diagnosis conclusion must use the bundled completed icon on the same horizontal centerline as its title " +
            $"(icon={conclusionIcon.Bounds}; title={conclusionTitle.Bounds})");
        var bannerIcon = Descendants(tabs.SelectedTab!).Single(control => control.Name == "InspectionConclusionStatusIcon");
        var metricIcons = Descendants(tabs.SelectedTab!)
            .Where(control => control.Name.StartsWith("InspectionConclusionMetricIcon", StringComparison.Ordinal))
            .ToArray();
        var bannerCenter = bannerIcon.RectangleToScreen(bannerIcon.ClientRectangle).Left + bannerIcon.Width / 2;
        Check(metricIcons.Length == 4 && metricIcons.All(icon =>
                  icon.RectangleToScreen(icon.ClientRectangle).Left + icon.Width / 2 == bannerCenter),
            "the conclusion banner and all four status rows must share one icon centerline");
        Check(conclusionMetrics is not null && suggestedActions is not null && quickHelp is not null
              && conclusionMetrics.Width > 180 && suggestedActions.Width > 180 && quickHelp.Width > 180
              && suggestedActions.Top >= conclusionMetrics.Bottom && quickHelp.Top >= suggestedActions.Bottom,
            "the diagnosis sidebar must keep full-width metrics, numbered guidance and quick-help sections in design order");
        var sidebarIconControls = new[] { conclusionMetrics!, suggestedActions!, quickHelp! }
            .SelectMany(Descendants)
            .Where(IsBundledIcon)
            .ToArray();
        Check(sidebarIconControls.All(icon => icon.Width >= 20 && icon.Height >= 20
              && icon.Parent!.RectangleToScreen(icon.Parent.ClientRectangle)
                  .Contains(icon.RectangleToScreen(icon.ClientRectangle))),
            "diagnosis conclusion icons must have an unclipped square drawing area inside their parent");
        for (var row = 0; row < 4; row++)
        {
            var icon = ((TableLayoutPanel)conclusionMetrics!).GetControlFromPosition(0, row)!;
            var caption = ((TableLayoutPanel)conclusionMetrics).GetControlFromPosition(1, row)!;
            Check(Math.Abs((icon.Top + icon.Height / 2) - (caption.Top + caption.Height / 2)) <= 1,
                $"diagnosis metric row {row} icon and caption must share the same horizontal centerline");
        }
        foreach (var section in new[] { suggestedActions!, quickHelp! })
        {
            var icon = ((TableLayoutPanel)section).GetControlFromPosition(0, 0)!;
            var caption = ((TableLayoutPanel)section).GetControlFromPosition(1, 0)!;
            Check(Math.Abs((icon.Top + icon.Height / 2) - (caption.Top + caption.Height / 2)) <= 1,
                $"{section.Name} icon and title must share the same horizontal centerline");
        }
        var explanation = Descendants(tabs.SelectedTab!).Single(control => control.Name == "InspectionExplanation");
        Check(!Descendants(explanation).OfType<Label>().Any(label => label.AutoEllipsis),
            "diagnosis explanation and legend text must display directly without hover-only ellipsis");
        Check(Enumerable.Range(1, 4).All(index =>
                Descendants(explanation).Single(control => control.Name == $"InspectionLegendBody{index}").Width > 0),
            "all diagnosis legend descriptions must receive visible layout width");
        Check(explanation.Padding.Top == explanation.Padding.Bottom && explanation.Padding.Top == 14,
            "the diagnosis explanation content must be vertically centered with symmetric padding");
        var inspectionPageBounds = tabs.SelectedTab!.RectangleToScreen(tabs.SelectedTab.ClientRectangle);
        var explanationBounds = explanation.RectangleToScreen(explanation.ClientRectangle);
        var explanationIcons = Descendants(explanation).Where(IsBundledIcon).ToArray();
        var explanationLayout = (TableLayoutPanel)explanation.Controls[0];
        var explanationNote = (TableLayoutPanel)explanationLayout.GetControlFromPosition(1, 0)!;
        var explanationTitle = explanationNote.GetControlFromPosition(0, 0)!;
        var explanationBody = explanationNote.GetControlFromPosition(0, 1)!;
        var explanationTitleCenter = explanationTitle.RectangleToScreen(explanationTitle.ClientRectangle).Top
                                     + explanationTitle.Height / 2;
        var explanationBodyTop = explanationBody.RectangleToScreen(explanationBody.ClientRectangle).Top;
        Check(explanationIcons.All(icon =>
                  icon.RectangleToScreen(icon.ClientRectangle).Top + icon.Height / 2 == explanationTitleCenter)
              && Enumerable.Range(0, 4).Select(index =>
                      ((TableLayoutPanel)explanationLayout.GetControlFromPosition(index + 2, 0)!)
                      .GetControlFromPosition(1, 1)!.RectangleToScreen(
                          ((TableLayoutPanel)explanationLayout.GetControlFromPosition(index + 2, 0)!)
                          .GetControlFromPosition(1, 1)!.ClientRectangle).Top)
                  .All(top => top == explanationBodyTop),
            "the diagnosis explanation icon/title and all five description rows must share common baselines");
        var clippedExplanationControls = Descendants(explanation).Where(control => control.Visible && control is Label or TextBox)
            .Where(control => !explanationBounds.Contains(control.RectangleToScreen(control.ClientRectangle))).ToArray();
        Check(clippedExplanationControls.Length == 0
              && inspectionPageBounds.Bottom - explanationBounds.Bottom is >= 8 and <= 24,
            $"every diagnosis explanation caption and description must remain inside the bottom card " +
            $"(page={inspectionPageBounds}; strip={explanationBounds}; gap={inspectionPageBounds.Bottom - explanationBounds.Bottom}; " +
            $"clipped={string.Join(", ", clippedExplanationControls.Select(control => $"{control.Name}/{control.GetType().Name}:{control.RectangleToScreen(control.ClientRectangle)}"))})");
        Check(explanationIcons.Length == 5 && explanationIcons.All(icon => BundledIconSize(icon) >= 16)
              && explanationIcons.Select(BundledIconName)
                  .SequenceEqual(["Information", "Check", "Warning", "Information", "Unset"]),
            "the diagnostic explanation card must use bundled semantic icon components");
        tabs.SelectedIndex = 1;
        Application.DoEvents();
        Check(Descendants(tabs.SelectedTab!).Any(control => IsBundledIcon(control)
                && BundledIconName(control) == "Network"),
            "the default protocol step must use the network topology glyph shown in the design");
        var permissionsGrid = Field<DataGridView>(form, "PermissionsGrid");
        var protocolStatusColumn = Field<DataGridView>(form, "ProtocolsGrid").Columns["ProtocolCurrent"]!;
        Check(protocolStatusColumn.DefaultCellStyle.Alignment == DataGridViewContentAlignment.MiddleCenter
              && protocolStatusColumn.HeaderCell.Style.Alignment == DataGridViewContentAlignment.MiddleCenter,
            "the default-protocol status header and every status value must be centered in the column");
        var configurationChoices = Descendants(tabs.SelectedTab!).OfType<RadioButton>().ToArray();
        var inspectionFont = Field<DataGridView>(form, "InspectionGrid").DefaultCellStyle.Font!;
        foreach (var grid in new[] { Field<DataGridView>(form, "ProtocolsGrid"), permissionsGrid })
        {
            Check(grid.Font.Equals(inspectionFont)
                  && grid.ColumnHeadersDefaultCellStyle.Font!.Equals(inspectionFont)
                  && grid.Rows.Cast<DataGridViewRow>().SelectMany(row => row.Cells.Cast<DataGridViewCell>())
                      .Where(cell => cell.Visible && cell is DataGridViewTextBoxCell)
                      .All(cell => cell.InheritedStyle.Font!.Equals(inspectionFont)),
                $"{grid.Name}: control, header and actual text-cell fonts must match the diagnosis grid");
        }
        Check(configurationChoices.All(choice => Math.Abs(choice.Font.SizeInPoints - 9.25F) < .01F
                  && Descendants(choice.Parent!).OfType<Label>()
                      .All(description => Math.Abs(description.Font.SizeInPoints - 9.25F) < .01F))
              && Math.Abs(permissionsGrid.DefaultCellStyle.Font!.SizeInPoints - 9.25F) < .01F
              && Math.Abs(permissionsGrid.ColumnHeadersDefaultCellStyle.Font!.SizeInPoints - 9.25F) < .01F,
            "default-authentication choices and the DCOM permissions table must use the shared 9.25pt content font");
        Check(Descendants(form).OfType<DataGridView>()
                .All(grid => grid.CellBorderStyle == DataGridViewCellBorderStyle.None
                             && grid.ColumnHeadersBorderStyle == DataGridViewHeaderBorderStyle.None),
            "styled tables must disable native borders so only the single theme grid line remains");
        Check(Descendants(tabs.SelectedTab!).OfType<RadioButton>().All(choice =>
                  choice.GetType().Name == "ThemedRadioButton")
              && Field<DataGridView>(form, "ProtocolsGrid").Columns["ProtocolSelected"]!
                  .CellTemplate!.GetType().Name == "ThemedCheckBoxCell"
              && new[]
              {
                  "LocalAccess", "RemoteAccess", "LocalLaunch", "RemoteLaunch",
                  "LocalActivation", "RemoteActivation"
              }.All(column => permissionsGrid.Columns[column]!.CellTemplate!.GetType().Name == "ThemedCheckBoxCell"),
            "configuration choices must use app-owned radio and checkbox rendering instead of OS-dependent defaults");
        Check(permissionsGrid.Columns["PermissionScope"]!.Visible
              && permissionsGrid.Columns.Cast<DataGridViewColumn>().Where(column => column.Visible)
                  .Select(column => column.Name).SequenceEqual([
                      "PermissionArea", "PermissionScope", "Principal", "LocalAccess", "RemoteAccess", "LocalLaunch",
                      "RemoteLaunch", "LocalActivation", "RemoteActivation", "PermissionStatus"
                  ]),
            "the configuration permissions table must preserve the permission type and settings hierarchy");
        Check(permissionsGrid.Height >= 180,
            $"the configuration permissions table must retain the dominant lower-card space from the design (actual={permissionsGrid.Height})");
        var protocolSlimScroll = Descendants(tabs.SelectedTab!)
            .Single(control => control.Name == "ProtocolsGridSlimScrollBar");
        var permissionSlimScroll = Descendants(tabs.SelectedTab!)
            .Single(control => control.Name == "PermissionsGridSlimScrollBar");
        Check(protocolSlimScroll.Width <= 12 && permissionSlimScroll.Width <= 12
              && Field<DataGridView>(form, "ProtocolsGrid").ScrollBars == ScrollBars.None
              && permissionsGrid.ScrollBars is ScrollBars.None or ScrollBars.Horizontal,
            "configuration tables must replace the wide native vertical bars with app-owned slim scrollbars");
        var repairSection = Descendants(tabs.SelectedTab!).Single(c => c.Name == "EnvironmentRepairSection");
        Check(repairSection.Visible && Descendants(tabs.SelectedTab!).Count(c => c.GetType().Name == "StepBadge") == 5,
            "environment repair must be a fifth visible section in the editor");
        Check(!Descendants(tabs.SelectedTab!).Any(c => c.Name == "ConfigurationPlanActions"),
            "the summary must not duplicate the header actions");
        var credentialSection = Descendants(tabs.SelectedTab!)
            .Single(control => control.Name == "CredentialSection");
        var changeSection = Descendants(tabs.SelectedTab!)
            .Single(control => control.Name == "ConfigurationPlanSection");
        var configurationPageBounds = tabs.SelectedTab!.RectangleToScreen(tabs.SelectedTab.ClientRectangle);
        var topPreview = Descendants(tabs.SelectedTab!).OfType<Button>()
            .Single(button => button.Name == "PreviewConfigurationHeaderButton");
        var changesTab = Field<Button>(form, "ConfigurationChangesTabButton");
        var templateButton = Field<Button>(form, "ConfigurationTemplateButton");
        Check(changesTab.Text == "本次变更"
              && templateButton.Text == "配置模板"
              && changesTab.Parent?.Name == "ConfigurationPlanSection"
              && ReferenceEquals(changesTab.Parent, templateButton.Parent),
            "current changes and configuration templates must be peer tabs in the same card");
        var templateButtonType = templateButton.GetType();
        var templateKind = Convert.ToString(
            templateButtonType.GetProperty("Kind", PrivateInstance)?.GetValue(templateButton));
        var templateIcon = Convert.ToString(
            templateButtonType.GetProperty("Icon", PrivateInstance)?.GetValue(templateButton));
        var changesKind = Convert.ToString(
            changesTab.GetType().GetProperty("Kind", PrivateInstance)?.GetValue(changesTab));
        var selectedProperty = templateButtonType.GetProperty("Selected", PrivateInstance)!;
        var backgroundProperty = templateButtonType.GetProperty("EffectiveBackgroundColor", PrivateInstance)!;
        var borderProperty = templateButtonType.GetProperty("EffectiveBorderColor", PrivateInstance)!;
        Check(templateButtonType.Name == "ThemedButton"
              && templateKind == "Header"
              && changesKind == templateKind
              && templateIcon == "ConfigurationTemplate"
              && templateButton.Top == 0
              && templateButton.Height == 44
              && changesTab.Height == templateButton.Height
              && Math.Abs(changesTab.Width - templateButton.Width) <= 1
              && changesTab.Font.Equals(templateButton.Font),
            "both card tabs must use identical bounds, typography, borders, and icon sizing");
        Check((bool)selectedProperty.GetValue(changesTab)!
              && !(bool)selectedProperty.GetValue(templateButton)!
              && (Color)backgroundProperty.GetValue(changesTab)!
                  != (Color)backgroundProperty.GetValue(templateButton)!
              && (Color)borderProperty.GetValue(changesTab)!
                  == (Color)borderProperty.GetValue(templateButton)!,
            "tab selection must change only the background while preserving the shared border style");
        var changesContent = Descendants(changeSection)
            .Single(control => control.Name == "ConfigurationChangesContent");
        var templateContent = Descendants(changeSection)
            .Single(control => control.Name == "ConfigurationTemplateContent");
        Check(changesContent.Visible && !templateContent.Visible,
            "the current-changes content must be selected initially");
        templateButton.PerformClick();
        Application.DoEvents();
        Check(!changesContent.Visible && templateContent.Visible,
            "clicking the configuration-template tab must switch the card content");
        Check(!(bool)selectedProperty.GetValue(changesTab)!
              && (bool)selectedProperty.GetValue(templateButton)!
              && (Color)backgroundProperty.GetValue(changesTab)!
                  != (Color)backgroundProperty.GetValue(templateButton)!
              && (Color)borderProperty.GetValue(changesTab)!
                  == (Color)borderProperty.GetValue(templateButton)!,
            "the selected background must follow the active tab without changing its border");
        var templateLayout = (TableLayoutPanel)templateContent;
        var importCard = templateLayout.GetControlFromPosition(0, 0)!;
        var exportCard = templateLayout.GetControlFromPosition(0, 1)!;
        Check(importCard.Bottom < exportCard.Top && importCard.Width == exportCard.Width,
            "import and export must be separate, vertically spaced groups");
        foreach (var (group, action) in new[] { (importCard, "ImportConfigurationButton"), (exportCard, "ExportConfigurationButton") })
        {
            var title = Descendants(group).OfType<Label>().Single();
            var hint = Descendants(group).OfType<RichTextBox>().Single();
            var button = Descendants(group).OfType<Button>().Single();
            Check(button.Name == action && button.Visible && button.Enabled
                  && title.Font.Bold && !hint.Font.Bold && title.ForeColor != hint.ForeColor
                  && title.Bottom <= hint.Top && hint.Bottom < button.Top
                  && button.Top - hint.Bottom <= hint.Font.Height && hint.Width == button.Width,
                $"{action}: group the action with its own heading and selectable description");
        }
        changesTab.PerformClick();
        Application.DoEvents();
        Check(changesContent.Visible && !templateContent.Visible,
            "clicking the current-changes tab must restore its content");
        Check(Descendants(templateContent).OfType<Button>().Count(button =>
                  button.Text is "导入配置" or "导出配置") == 2,
            "the configuration-template content must expose import and export actions directly");
        Check(credentialSection.Height <= 160
              && changeSection.Parent!.ClientSize.Height - changeSection.Bottom >= 8
              && topPreview.RectangleToScreen(topPreview.ClientRectangle).Top - configurationPageBounds.Top >= 36,
            $"configuration cards must make room for header actions below the window chrome " +
            $"(credential={credentialSection.Bounds}; changes={changeSection.Bounds}; preview={topPreview.Bounds})");
        var configurationActions = Descendants(tabs.SelectedTab!).OfType<Button>()
            .Where(button => button.Text is "预览变更" or "执行配置").ToArray();
        Check(configurationActions.Length == 2
              && configurationActions.Select(button => button.Width).Distinct().Count() == 1,
            "exactly two configuration actions must share the header");
        var userActions = Field<Button>(form, "UserActionsButton");
        var createUser = Field<ToolStripMenuItem>(form, "CreateUserMenuItem");
        var statusIcon = Field<Control>(form, "UserStatusIcon");
        var userStatus = Field<Label>(form, "UserStatusLabel");
        Check(statusIcon.Visible && userActions.ContextMenuStrip!.Items.Contains(createUser)
              && createUser.Available && !createUser.Enabled
              && userStatus.ContextMenuStrip?.Items.Find("CopyMessage", false).Length == 1
              && !Descendants(credentialSection).OfType<Button>().Any(button => button.Text == "创建用户"),
            "creation must stay in the user menu and the status text must remain copyable");
        var credentialHint = Descendants(credentialSection).Single(control =>
            control.Text == UiText.Get("App.MainForm_Designer.ValidateCredentialsBeforeApplyingConfigurationOrTesting"));
        Check(credentialHint.Visible, "show the validation prerequisite before verification");
        form.ShowLocalizedUserStatus(() => "验证成功", canCreate: false, isSuccess: true);
        Check(!credentialHint.Visible && userStatus.Visible, "hide only the prerequisite after successful validation");
        form.ShowLocalizedUserStatus(() => "用户不存在", canCreate: true, isSuccess: false);
        Check(credentialHint.Visible, "restore the prerequisite after unsuccessful validation");
        Check(createUser.Available && createUser.Enabled && createUser.Text == "创建用户",
            "a missing user must enable the permanent creation menu action");
        form.ShowLocalizedUserStatus(() => UiText.Get("App.MainForm.UserDetailsChangedPleaseValidateAgain"),
            canCreate: false, isSuccess: false, neutral: true);
        Check(createUser.Available && !createUser.Enabled,
            "resetting validation must disable, not hide, the creation menu action");
        Check(userActions.Text == "用户管理 ▾"
              && userActions.Height == 32
              && TextRenderer.MeasureText(userActions.Text, userActions.Font).Width + 42 <= userActions.Width,
            $"the user actions menu button must show its full label at the shared button height " +
            $"(text={userActions.Text}, size={userActions.Size})");
        tabs.SelectedIndex = 2;
        Application.DoEvents();
        Check(Descendants(tabs.SelectedTab!).Any(control => IsBundledIcon(control)
                && BundledIconName(control) == "Server"),
            "the remote OPC DA server card must include its server glyph");
        Check(!Descendants(form).OfType<Label>().Any(label => label.Visible
                && label.Text == UiText.Get("App.Connection.Workspace")),
            "the connection result tabs must not be wrapped in an extra titled workspace card");
        var connectionSummary = Descendants(form).OfType<TableLayoutPanel>()
            .Single(control => control.Name == "ConnectionSummary");
        Check(Descendants(connectionSummary).Any(control => control.Name == "ConnectionSummaryBanner"),
            "the connection summary must include the green/red status banner from the design");
        Check(connectionSummary.Width is >= 420 and <= 500,
            $"the connection summary must retain the design's approximately 2:1 server-to-summary ratio (actual content width={connectionSummary.Width})");
        var connectionHost = Field<TextBox>(form, "HostTextBox");
        var connectionPort = Field<TextBox>(form, "PortTextBox");
        Check(Math.Abs(connectionHost.Width - connectionPort.Width) <= 2,
            $"the connection server fields must use equal columns (host={connectionHost.Width}, port={connectionPort.Width})");
        Field<TabControl>(form, "MainTabs").SelectedIndex = 3;
        Application.DoEvents();
        var networkSuggestion = Descendants(form).Single(control => control.Name == "NetworkSuggestion");
        Check(!networkSuggestion.Visible, "do not suggest actions before checking the network");
        Field<TextBox>(form, "NetworkHostTextBox").Text = "localhost";
        Field<TabControl>(form, "_firewallTabs").SelectedIndex = 1;
        Field<Button>(form, "FirewallAddButton").PerformClick();
        RowSource(PortRows(form).Last()).Text = "192.168.100.10-192.168.100.20";
        RowPort(PortRows(form).Last()).Text = "4840";
        Field<Button>(form, "FirewallAddButton").PerformClick();
        RowSource(PortRows(form).Last()).Text = "192.168.100.32/28";
        RowPort(PortRows(form).Last()).Text = "5353";
        RowProtocol(PortRows(form).Last()).SelectedIndex = 1;
        var lastPortRow = PortRows(form).Last();
        var portViewport = (ScrollableControl)lastPortRow.Parent!;
        portViewport.ScrollControlIntoView(lastPortRow);
        Application.DoEvents();
        Check(portViewport.RectangleToScreen(portViewport.ClientRectangle)
                .Contains(lastPortRow.RectangleToScreen(lastPortRow.ClientRectangle)),
            "the selected firewall row must be wholly visible without a clipped neighbouring-row fragment");
        Field<Button>(form, "NetworkCheckButton").PerformClick();
        PumpUntil(() => !Field<TextBox>(form, "NetworkHostTextBox").ReadOnly, "preview check must complete");
        Check(networkSuggestion.Visible, "show network advice once results have arrived");
        Check(Enumerable.Range(1, 3).All(index =>
                Descendants(networkSuggestion).Any(control => control.Name == $"NetworkSuggestionStep{index}")),
            "the network advice strip must include the three numbered step markers from the design");
        var suggestionCenter = networkSuggestion.RectangleToScreen(networkSuggestion.ClientRectangle).Top
            + networkSuggestion.ClientSize.Height / 2;
        var suggestionTitle = Descendants(networkSuggestion)
            .Single(control => control.Name == "NetworkSuggestionTitle");
        var suggestionItems = Enumerable.Range(1, 3).Select(index => Descendants(networkSuggestion)
            .Single(control => control.Name == $"NetworkSuggestionStep{index}"));
        Check(new[] { suggestionTitle }.Concat(suggestionItems).All(control =>
                Math.Abs(control.RectangleToScreen(control.ClientRectangle).Top
                    + control.ClientSize.Height / 2 - suggestionCenter) <= 2 * form.DeviceDpi / 96),
            "the network advice title and numbered steps must be vertically centered in the strip");
        var networkGrid = Field<DataGridView>(form, "NetworkGrid");
        var networkSummary = Field<TableLayoutPanel>(form, "_networkSummaryPanel");
        var networkGridBounds = networkGrid.RectangleToScreen(networkGrid.ClientRectangle);
        var networkSummaryBounds = networkSummary.RectangleToScreen(networkSummary.ClientRectangle);
        Check(Math.Abs(networkGridBounds.Right - networkSummaryBounds.Right
                       - SystemInformation.VerticalScrollBarWidth) <= 2,
            $"network summary must reserve the results scrollbar gutter " +
            $"(summaryRight={networkSummaryBounds.Right}, gridRight={networkGridBounds.Right})");
        Check(networkSummary.Height <= 90 * form.DeviceDpi / 96,
            $"network summary must remain compact and leave room for results (height={networkSummary.Height})");
        Check(Math.Abs(networkGrid.DefaultCellStyle.Font!.SizeInPoints - 9.25F) < .01F
              && Math.Abs(networkGrid.ColumnHeadersDefaultCellStyle.Font!.SizeInPoints - 9.25F) < .01F
              && Math.Abs(Field<TextBox>(form, "NetworkHostTextBox").Font.SizeInPoints - 9.25F) < .01F
              && Math.Abs(Field<TextBox>(form, "NetworkPortTextBox").Font.SizeInPoints - 9.25F) < .01F
              && Math.Abs(RowPort(PortRows(form).First()).Font.SizeInPoints - 9.25F) < .01F
              && Math.Abs(RowProtocol(PortRows(form).First()).Font.SizeInPoints - 9.25F) < .01F,
            "network page tables and inputs must use the shared 12-13 DIP body typography instead of oversized local fonts");
        foreach (var language in new[] { "zh-CN", "en-US" })
        foreach (var width in new[] { 1180, 1440, 1536 })
        {
            SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), language);
            form.Size = new Size(width, width == 1180 ? 760 : width == 1536 ? 1024 : 900);
            Field<TabControl>(form, "MainTabs").SelectedIndex = 0;
            Application.DoEvents();
            var inspectionPage = Field<TabControl>(form, "MainTabs").SelectedTab!;
            var slots = (Rectangle[])metricBoundsMethod!.Invoke(null, [summaryStrip.ClientSize])!;
            var requiredLabel = TextRenderer.MeasureText(UiText.Get("App.Inspection.Required"), summaryLabelFont,
                Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            Check(slots[^1].Width - 44 >= requiredLabel.Width,
                $"{language} {width}: show the complete required count label");
            var dateWidth = TextRenderer.MeasureText("2026-12-18", summaryStrip.Font,
                Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            Check(slots[0].Width - 44 >= dateWidth, $"{language} {width}: fit the diagnosis date");
            foreach (var actionName in new[] { "CheckButton", "ExportReportButton" })
            {
                var action = Field<Button>(form, actionName);
                var actionBounds = action.RectangleToScreen(action.ClientRectangle);
                Check(action.Visible && inspectionPage.RectangleToScreen(inspectionPage.ClientRectangle).Contains(actionBounds)
                      && TextRenderer.MeasureText(action.Text, action.Font,
                          new Size(int.MaxValue, action.Height), TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width
                          + 48 <= action.ClientSize.Width,
                    $"{language} {width}: diagnosis header action {actionName} must remain fully visible without clipped text or icon");
                for (Control? ancestor = action.Parent; ancestor is not null && ancestor != inspectionPage; ancestor = ancestor.Parent)
                    Check(ancestor.RectangleToScreen(ancestor.ClientRectangle).Contains(actionBounds),
                        $"{language} {width}: diagnosis header action {actionName} must not be clipped by {ancestor.GetType().Name}");
            }
            var export = Field<Button>(form, "ExportReportButton");
            var run = Field<Button>(form, "CheckButton");
            var runBounds = run.RectangleToScreen(run.ClientRectangle);
            var exportBounds = export.RectangleToScreen(export.ClientRectangle);
            var conclusion = Field<Control>(form, "_inspectionSidebarOverview");
            var conclusionBounds = conclusion.RectangleToScreen(conclusion.ClientRectangle);
            Check(exportBounds.Left == conclusionBounds.Left && runBounds.Right == conclusionBounds.Right,
                $"{language} {width}: diagnosis actions must align with the conclusion card " +
                $"({exportBounds.Left}..{runBounds.Right}, card {conclusionBounds.Left}..{conclusionBounds.Right})");
            Check(exportBounds.Right < runBounds.Left && exportBounds.Size == runBounds.Size,
                $"{language} {width}: export must be to the left of the primary action");
            Field<TabControl>(form, "MainTabs").SelectedIndex = 1;
            Application.DoEvents();
            var applyAction = Field<Button>(form, "ConfigureButton");
            var previewAction = Field<Button>(form, "PreviewConfigurationButton");
            var applyBounds = applyAction.RectangleToScreen(applyAction.ClientRectangle);
            var previewBounds = previewAction.RectangleToScreen(previewAction.ClientRectangle);
            var changesBounds = changeSection.RectangleToScreen(changeSection.ClientRectangle);
            Check(previewBounds.Left == changesBounds.Left && applyBounds.Right == changesBounds.Right
                  && previewBounds.Size == applyBounds.Size && previewBounds.Right < applyBounds.Left,
                $"{language} {width}: configuration actions must align with the changes and templates card " +
                $"({previewBounds.Left}..{applyBounds.Right}, card {changesBounds.Left}..{changesBounds.Right})");
            Check(applyBounds == runBounds && previewBounds == exportBounds,
                $"{language} {width}: diagnosis and configuration actions must have identical screen bounds");
            static int InlineGap(Control input)
            {
                var shell = input.Parent!;
                var label = shell.Parent!.Controls.OfType<Label>()
                    .Single(l => l.Right <= shell.Left && l.Top < shell.Bottom && l.Bottom > shell.Top);
                return shell.Left - label.Left - label.PreferredWidth;
            }
            var credentialGap = InlineGap(Field<Control>(form, "UserNameTextBox"));
            var authenticationChoices = Descendants(form).OfType<RadioButton>().ToArray();
            var invalidChoices = authenticationChoices.Where(choice =>
                !choice.Parent!.ClientRectangle.Contains(choice.Bounds)
                || TextRenderer.MeasureText(choice.Text, choice.Font).Width + 18 > choice.Width).ToArray();
            Check(authenticationChoices.Length == 6 && invalidChoices.Length == 0,
                $"{language} {width}: all authentication choices must wrap as complete, unclipped controls at the supported minimum width " +
                $"(count={authenticationChoices.Length}; invalid={string.Join(", ", invalidChoices.Select(choice => $"{choice.Text}:{choice.Bounds}/{choice.Parent!.ClientRectangle}"))})");
            foreach (var page in new[] { 2, 3 })
            {
                Field<TabControl>(form, "MainTabs").SelectedIndex = page;
                Application.DoEvents();
                var names = page == 2
                    ? new[] { "HostTextBox", "PortTextBox", "ProgIdTextBox", "ClsidTextBox", "TestConnectionButton" }
                    : new[] { "NetworkHostTextBox", "NetworkServerTextBox", "NetworkPortTextBox", "NetworkCheckButton", "FirewallOpenButton", "NetworkGrid" };
                foreach (var name in names)
                {
                    var control = Field<Control>(form, name);
                    var clientBounds = form.RectangleToScreen(form.ClientRectangle);
                    var controlBounds = control.RectangleToScreen(control.ClientRectangle);
                    Check(control.Visible && clientBounds.Contains(controlBounds),
                        $"{language} {width}: {name} must fit inside its page (client={clientBounds}, control={controlBounds})");
                }
                if (page == 2)
                {
                    foreach (var name in new[] { "ClearMonitorsButton" })
                    {
                        var button = Descendants(form).Single(control => control.Name == name);
                        var bounds = button.RectangleToScreen(button.ClientRectangle);
                        for (Control? parent = button.Parent; parent is not null; parent = parent.Parent)
                            Check(parent.RectangleToScreen(parent.ClientRectangle).Contains(bounds),
                                $"{language} {width}: {name} must not be clipped by {parent.GetType().Name}");
                    }
                    var action = Field<Control>(form, "TestConnectionButton");
                    var host = Field<Control>(form, "HostTextBox");
                    Check(action.PointToScreen(new Point(0, action.Height)).Y < host.PointToScreen(Point.Empty).Y,
                        "the connection action must sit in the header above the server fields");
                }
                else
                {
                    foreach (var name in new[] { "NetworkHostTextBox", "NetworkServerTextBox", "NetworkPortTextBox" })
                    {
                        var gap = InlineGap(Field<Control>(form, name));
                        Check(gap == credentialGap, $"{language} {width}: {name} label gap {gap}px should match credentials {credentialGap}px");
                    }
                    var title = Field<TextBox>(form, "_networkNotice");
                    Check(title.Text.Contains("RPC") && title.Text.Contains(language == "zh-CN" ? "本机" : "Local"),
                        $"{language} {width}: distinguish local RPC from a remote test in the summary");
                    var rpcRow = Field<DataGridView>(form, "NetworkGrid").Rows[0];
                    foreach (var column in new[] { "NetworkItem", "NetworkValue", "NetworkDetail" })
                    {
                        var cell = rpcRow.Cells[column];
                        var style = cell.InheritedStyle;
                        var text = TextRenderer.MeasureText(Convert.ToString(cell.Value), style.Font,
                            Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                        Check(text.Width + style.Padding.Horizontal <= cell.Size.Width,
                            $"{language} {width}: RPC {column} should fit the first row");
                    }
                    var timing = Field<TextBox>(form, "_networkTiming");
                    var detail = Field<TextBox>(form, "_networkNoticeDetail");
                    Check(timing.Text.StartsWith(UiText.Get("App.Network.CheckedAt", "")) &&
                          detail.Text == UiText.Get("App.Network.CompletedWithInfo", 7, 3, 4, 0),
                        $"{language} {width}: distinguish informational rows from issues in the selected language");
                    var target = Field<Control>(form, "NetworkHostTextBox");
                    var local = RowPort(PortRows(form).First());
                    var check = Field<Control>(form, "NetworkCheckButton");
                    var add = Field<Control>(form, "FirewallAddButton");
                    var open = Field<Control>(form, "FirewallOpenButton");
                    var grid = Field<Control>(form, "NetworkGrid");
                    Check(target.PointToScreen(Point.Empty).Y < grid.PointToScreen(Point.Empty).Y
                        && local.PointToScreen(Point.Empty).Y > target.PointToScreen(Point.Empty).Y
                        && local.PointToScreen(Point.Empty).Y < grid.PointToScreen(Point.Empty).Y,
                        "port settings must sit between connection settings and results");
                    Check(check.Width == open.Width,
                        $"primary network actions must use the same width: {language} {width}");
                    var addBounds = add.RectangleToScreen(add.ClientRectangle);
                    var openBounds = open.RectangleToScreen(open.ClientRectangle);
                    Check(addBounds.Top == openBounds.Top && addBounds.Height == openBounds.Height
                          && addBounds.Right < openBounds.Left,
                        $"local port actions must be an aligned add/open group: {language} {width} add={addBounds} open={openBounds}");
                    Check(open.Parent!.ClientSize.Width - (open.Right) <= 16,
                        $"local port action group must remain right aligned: {language} {width}");
                    for (Control? ancestor = open.Parent; ancestor is not null; ancestor = ancestor.Parent)
                        Check(ancestor.RectangleToScreen(ancestor.ClientRectangle).Contains(openBounds),
                            $"{language} {width}: firewall action must not be clipped by {ancestor.GetType().Name}");
                    if (width == 1180)
                        Check(grid.ClientSize.Height - Field<DataGridView>(form, "NetworkGrid").ColumnHeadersHeight >= 40,
                            $"{language} {width}: results must retain space for a visible data row after adding ports " +
                            $"(gridHeight={grid.ClientSize.Height}, header={Field<DataGridView>(form, "NetworkGrid").ColumnHeadersHeight})");
                    if (width is 1180 or 1536)
                    {
                        var firewallViewport = (ScrollableControl)PortRows(form).First().Parent!;
                        Check(firewallViewport.Parent!.ClientRectangle.Contains(firewallViewport.Bounds),
                            $"{language} {width}: the firewall list must fit its card " +
                            $"(viewport={firewallViewport.Bounds}, card={firewallViewport.Parent.ClientSize})");
                        Check(firewallViewport.ClientSize.Height >= PortRows(form).First().Height * 2,
                            $"{language} {width}: the local-port card must use the compact summary's freed space " +
                            $"to show at least two complete rows (viewport={firewallViewport.ClientSize.Height})");
                    }
                }
                if (screenshots is not null)
                {
                    foreach (var shell in Descendants(form).Where(control => control.Visible
                                 && control.GetType().Name is "InputShellPanel" or "CompactPortInput"))
                        Check(Math.Abs(shell.Height - 32 * shell.DeviceDpi / 96) <= 1,
                            $"{language} {width}: visible input shell {shell.GetType().Name} must share the 32px baseline (actual={shell.Height})");
                    Directory.CreateDirectory(screenshots);
                    using var image = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                    image.Save(Path.Combine(screenshots, $"{language}-{width}-{(page == 2 ? "connection" : "network")}.png"));
                }
            }
            foreach (var (page, pageName, bottomControlName) in new[]
                     {
                         (0, "diagnosis", "InspectionExplanation"),
                         (1, "configuration", "PermissionsGrid"),
                     })
            {
                Field<TabControl>(form, "MainTabs").SelectedIndex = page;
                Application.DoEvents();
                var bottomControl = Descendants(tabs.SelectedTab!).Single(control => control.Name == bottomControlName);
                var pageBounds = tabs.SelectedTab!.RectangleToScreen(tabs.SelectedTab.ClientRectangle);
                var bottomBounds = bottomControl.RectangleToScreen(bottomControl.ClientRectangle);
                Check(bottomControl.Visible && pageBounds.Contains(bottomBounds),
                    $"{language} {width}: {bottomControlName} must remain fully visible inside the {pageName} page " +
                    $"(page={pageBounds}, control={bottomBounds})");
                if (page == 1)
                {
                    Check(userStatus.Text == UiText.Get("App.MainForm.UserDetailsChangedPleaseValidateAgain"),
                        $"{language} {width}: the credential status must follow the selected language");
                    foreach (var grid in new[] { permissionsGrid, Field<DataGridView>(form, "ProtocolsGrid") })
                        Check(grid.DisplayedRowCount(includePartialRow: false) >= 1,
                            $"{language} {width}: {grid.Name} must show a complete row " +
                            $"(height={grid.ClientSize.Height}, header={grid.ColumnHeadersHeight}, first={grid.Rows[0].Height})");
                    var scrollbar = permissionsGrid.Controls.OfType<HScrollBar>().FirstOrDefault(bar => bar.Visible);
                    var cell = permissionsGrid.Rows[permissionsGrid.FirstDisplayedScrollingRowIndex].Cells["PermissionArea"];
                    var bounds = (Rectangle)permissionsGrid.GetType().GetMethod("GetTextBounds", PrivateInstance)!
                        .Invoke(permissionsGrid, [cell])!;
                    Check(bounds.Bottom <= (scrollbar?.Top ?? permissionsGrid.ClientSize.Height),
                        $"{language} {width}: center merged permission text above the scrollbar " +
                        $"(bottom={bounds.Bottom}, scrollbar={scrollbar?.Top})");
                }
                if (screenshots is not null)
                {
                    Directory.CreateDirectory(screenshots);
                    using var image = new Bitmap(form.Width, form.Height);
                    form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                    image.Save(Path.Combine(screenshots, $"{language}-{width}-{pageName}.png"));
                    foreach (var shell in Descendants(form).Where(control => control.Visible
                                 && control.GetType().Name is "InputShellPanel" or "CompactPortInput"))
                        Check(Math.Abs(shell.Height - 32 * shell.DeviceDpi / 96) <= 1,
                            $"{language} {width} {pageName}: input shells must share the 32px baseline (actual={shell.Height})");
                }
            }
        }
        SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), "zh-CN");
        CheckTableSplitters(form, screenshots);
        form.Hide();
    }

    private static void CheckTableSplitters(MainForm form, string? screenshots)
    {
        var tabs = Field<TabControl>(form, "MainTabs");
        var historyTabs = Field<TabControl>(form, "_connectionResultsTabs");
        foreach (var (page, name, upper, lower) in new[]
        {
            (0, "InspectionSplitter", "InspectionGrid", "DcomRolePermissionsGrid"),
            (1, "ConfigurationSplitter", "ProtocolsGrid", "PermissionsGrid"),
            (2, "HistorySplitter", "_connectionHistoryGrid", "_connectionHistoryDetails"),
            (3, "NetworkSplitter", "_firewallRowsHost", "NetworkGrid")
        })
        {
            form.Size = new Size(1440, 900);
            tabs.SelectedIndex = page;
            if (page == 1) Field<Button>(form, "ConfigurationTemplateButton").PerformClick();
            if (page == 2) historyTabs.SelectedIndex = 1;
            Application.DoEvents();
            var grip = Descendants(tabs.SelectedTab!).SingleOrDefault(control => control.Name == name);
            Check(grip is { Visible: true } && grip.Cursor == Cursors.HSplit, $"{name} needs a visible drag handle");
            if (grip is null) continue;
            var top = Field<Control>(form, upper);
            var bottom = Field<Control>(form, lower);
            int startTop = top.Height, startBottom = bottom.Height;
            var card = top.Parent;
            while (card is not null && card.GetType().Name != "ThemedPanel") card = card.Parent;
            var previousBottom = card?.Height ?? 0;
            bool oldCornersInvalidated = false;
            if (card is not null)
            {
                card.Invalidated += (_, e) =>
                {
                    if (card.Height > previousBottom && e.InvalidRect.Contains(3, previousBottom - 3)
                        && e.InvalidRect.Contains(card.Width - 4, previousBottom - 3))
                        oldCornersInvalidated = true;
                };
            }
            // The port viewport can raise SizeChanged twice for the same size when its scrollbar hides.
            var topSize = top.Size;
            var bottomSize = bottom.Size;
            int topResizes = 0, bottomResizes = 0;
            top.SizeChanged += (_, _) =>
            {
                if (topSize != top.Size) topResizes++;
                topSize = top.Size;
            };
            bottom.SizeChanged += (_, _) =>
            {
                if (bottomSize != bottom.Size) bottomResizes++;
                bottomSize = bottom.Size;
            };
            void Drag(int delta, bool cancel = false, bool releaseImmediately = false)
            {
                var origin = grip.PointToScreen(new Point(grip.Width / 2, grip.Height / 2));
                void Send(uint message, int distance)
                {
                    var point = grip.PointToClient(new Point(origin.X, origin.Y + distance));
                    SendGridMouseMessage(grip.Handle, message, message == 0x0202 ? IntPtr.Zero : (IntPtr)1,
                        (IntPtr)((point.Y << 16) | (point.X & 0xffff)));
                }
                int Distance() => grip.PointToScreen(new Point(grip.Width / 2, grip.Height / 2)).Y - origin.Y;
                int beforeTop = top.Height, beforeBottom = bottom.Height;
                Send(0x0201, 0);
                foreach (int distance in cancel ? new[] { 8, -6, 16, delta } : new[] { delta })
                {
                    topResizes = bottomResizes = 0;
                    // Several moves arrive before the UI has time to present the next frame.
                    Send(0x0200, distance / 2);
                    Send(0x0200, distance);
                    if (releaseImmediately) break;
                    Application.DoEvents();
                    Check(Math.Abs(distance) > 100 ? Distance() != 0 : Distance() == distance,
                        $"{name}: handle must follow the pointer before release ({Distance()} vs {distance})");
                    Check(grip.Capture && top.Height == beforeTop + Distance() && bottom.Height == beforeBottom - Distance(),
                        $"{name}: both views must resize together during drag");
                    Check(topResizes == 1 && bottomResizes == 1,
                        $"{name}: one layout per batch of moves ({topResizes}/{bottomResizes})");
                }
                var beforeRelease = Distance();
                if (cancel)
                {
                    Send(0x0200, 12);
                    grip.Capture = false;
                }
                Send(0x0202, delta);
                Application.DoEvents();
                Check(!grip.Capture && Distance() == (cancel ? 0 : releaseImmediately ? delta : beforeRelease),
                    $"{name}: release must keep the last position, including at the limits");
            }
            // A one-row diagnosis starts near its minimum. Expand first when there is no room to shrink.
            var change = page == 0 && startTop >= 110 ? -48 : 48;
            Drag(change, cancel: true);
            Check(page == 2 || oldCornersInvalidated, $"{name}: growing a card must repaint both old bottom corners");
            Check(top.Height == startTop && bottom.Height == startBottom, $"{name}: lost capture must cancel the drag");
            Drag(change);
            Check(top.Height == startTop + change && bottom.Height == startBottom - change,
                $"{name}: dragging must redistribute height between both views ({startTop}/{startBottom} -> {top.Height}/{bottom.Height})");
            if (screenshots is not null && page <= 1)
            {
                using var image = new Bitmap(form.Width, form.Height);
                form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                image.Save(Path.Combine(screenshots, $"{name}-dragged.png"));
            }
            tabs.SelectedIndex = 4;
            tabs.SelectedIndex = page;
            Application.DoEvents();
            Check(top.Height == startTop + change, $"{name}: switching pages must keep each chosen height");
            Drag(-change, releaseImmediately: true);
            Check(top.Height == startTop && bottom.Height == startBottom, $"{name}: dragging back must restore both heights");
            SendGridMouseMessage(grip.Handle, 0x0100, (IntPtr)Keys.Down, IntPtr.Zero);
            Check(top.Height > startTop, $"{name}: Down must expand the upper view");
            SendGridMouseMessage(grip.Handle, 0x0100, (IntPtr)Keys.Up, IntPtr.Zero);
            Check(top.Height == startTop, $"{name}: Up must shrink the upper view");
            Drag(2000);
            var expanded = top.Height;
            Check(bottom.Height >= 70 && !grip.Capture, $"{name}: stop before hiding the lower view and release the mouse");
            form.Size = form.MinimumSize;
            Application.DoEvents();
            Check(bottom.Height >= 70 && grip.Visible, $"{name}: protect the lower view on window shrink ({bottom.Height})");
            form.Size = new Size(1440, 900);
            Application.DoEvents();
            Check(top.Height == expanded, $"{name}: resizing the window must not erase a manual height");
            Drag(-2000);
            Check(top.Height >= 48 && top.Height < startTop, $"{name}: keep the upper view reachable ({top.Height})");
            var center = (IntPtr)((grip.Height / 2 << 16) | (grip.Width / 2));
            SendGridMouseMessage(grip.Handle, 0x0203, (IntPtr)1, center);
            SendGridMouseMessage(grip.Handle, 0x0202, IntPtr.Zero, center);
            Application.DoEvents();
            Check(top.Height == startTop && bottom.Height == startBottom,
                $"{name}: double-click must restore default layout ({top.Height}/{bottom.Height})");
        }

        var log = Field<SplitContainer>(form, "_logSplit");
        var toggle = Field<Button>(form, "_logToggle");
        toggle.PerformClick();
        Application.DoEvents();
        var bar = log.SplitterRectangle;
        var original = log.SplitterDistance;
        var saved = Field<int>(form, "_connectionLogHeight");
        var move = original > log.Panel1MinSize + 24 ? -24 : 24;
        void DragLog(uint message, int dy) => SendGridMouseMessage(log.Handle, message,
            message == 0x0202 ? IntPtr.Zero : (IntPtr)1, (IntPtr)(((bar.Top + bar.Height / 2 + dy) << 16) | bar.Width / 2));
        DragLog(0x0201, 0);
        DragLog(0x0200, move);
        Application.DoEvents();
        Check(log.SplitterDistance == original + move && Field<int>(form, "_connectionLogHeight") == saved,
            "log pane must resize live without saving an intermediate height");
        log.Capture = false;
        DragLog(0x0202, move);
        Check(log.SplitterDistance == original, "losing capture must restore the log height");
        DragLog(0x0201, 0);
        DragLog(0x0200, move);
        DragLog(0x0202, move);
        Application.DoEvents();
        Check(log.SplitterDistance == original + move && Field<int>(form, "_connectionLogHeight") ==
              (int)Math.Round(log.Panel2.Height * 96d / form.DeviceDpi),
            "release must save the final log height");
        toggle.PerformClick();
    }

    private sealed class NonActivatingMainForm() : MainForm(
        new NeverWrite(), new NeverProbe(), new Inspector(),
        networkTools: new FakeNetworkTools { ReferenceResults = true },
        connectionHistoryDirectory: Path.Combine(Path.GetTempPath(), "DComEasy.UiLayout.history"),
        connectionLogPreferencePath: Path.Combine(Path.GetTempPath(), "DComEasy.UiLayout.log-height"),
        languagePreferencePath: Path.Combine(Path.GetTempPath(), "DComEasy.UiLayout.language"),
        initialUiCulture: System.Globalization.CultureInfo.GetCultureInfo("zh-CN"))
    {
        protected override bool ShowWithoutActivation => true;
    }

    private static DcomRolePermissionState[] CompletePermissionMatrix()
    {
        (string Name, string Sid)[] principals =
        [
            ("Administrators", "S-1-5-32-544"),
            ("SYSTEM", "S-1-5-18"),
            ("Everyone", "S-1-1-0"),
            ("ANONYMOUS LOGON", "S-1-5-7"),
            ("INTERACTIVE", "S-1-5-4"),
            ("NETWORK", "S-1-5-2")
        ];
        return (from area in Enum.GetValues<DcomPermissionArea>()
                from scope in Enum.GetValues<DcomPermissionScope>()
                from principal in principals
                select new DcomRolePermissionState(
                    area, scope, principal.Name, SidValue.Parse(principal.Sid),
                    DcomPermissionOrigin.Explicit,
                    area == DcomPermissionArea.Access
                        ? DcomRights.ExecuteLocal | DcomRights.ExecuteRemote
                        : DcomRights.ExecuteLocal | DcomRights.ExecuteRemote |
                          DcomRights.ActivateLocal | DcomRights.ActivateRemote,
                    DcomRights.None, DcomRights.None,
                    DcomPermissionApplicationState.Configured)).ToArray();
    }

    private static void CheckGridPaintPreservesGraphicsState(DataGridView grid)
    {
        using var image = new Bitmap(grid.Width, grid.Height);
        using var graphics = Graphics.FromImage(image);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        using var args = new PaintEventArgs(graphics, grid.ClientRectangle);
        grid.GetType().GetMethod("OnPaint", PrivateInstance)!.Invoke(grid, [args]);
        Check(graphics.SmoothingMode == System.Drawing.Drawing2D.SmoothingMode.None,
            $"{grid.Name} cell painting must not leak antialiasing into subsequent cells and grid lines");
    }

    private static void CheckMergedInteriorsAreUnlined(DataGridView grid, params string[] columns)
    {
        using var image = PaintGridWithPartialUpdates(grid);
        foreach (var columnName in columns)
        {
            var column = grid.Columns[columnName]!;
            for (var rowIndex = 0; rowIndex + 1 < grid.Rows.Count; rowIndex++)
            {
                var value = Convert.ToString(grid.Rows[rowIndex].Cells[column.Index].Value);
                var next = Convert.ToString(grid.Rows[rowIndex + 1].Cells[column.Index].Value);
                if (string.IsNullOrEmpty(value) || !string.Equals(value, next, StringComparison.Ordinal)) continue;
                var cell = grid.GetCellDisplayRectangle(column.Index, rowIndex, cutOverflow: true);
                var nextCell = grid.GetCellDisplayRectangle(column.Index, rowIndex + 1, cutOverflow: true);
                if (!grid.Rows[rowIndex + 1].Displayed || nextCell.Height < 3 || nextCell.Bottom <= cell.Bottom) continue;
                if (cell.Width < 8 || cell.Bottom <= 0 || cell.Bottom > image.Height) continue;
                var expected = grid.Rows[rowIndex].Cells[column.Index].InheritedStyle.BackColor;
                for (var y = Math.Max(0, cell.Bottom - 2); y < Math.Min(image.Height, cell.Bottom + 1); y++)
                {
                    var actual = image.GetPixel(cell.Left + 4, y);
                    Check(actual.ToArgb() == expected.ToArgb(),
                        $"{grid.Name}.{columnName} merged interior after row {rowIndex} must be background only " +
                        $"(actual={actual}; expected={expected})");
                }
            }
        }
    }

    private static void CheckVisibleGridLinesUseThemeColor(DataGridView grid, string columnName)
    {
        using var image = PaintGridWithPartialUpdates(grid);
        var column = grid.Columns[columnName]!;
        foreach (DataGridViewRow row in grid.Rows.Cast<DataGridViewRow>().Where(row => row.Displayed))
        {
            var cell = grid.GetCellDisplayRectangle(column.Index, row.Index, cutOverflow: true);
            if (cell.Width < 8 || cell.Bottom <= 0 || cell.Bottom > image.Height) continue;
            var actual = image.GetPixel(cell.Left + 4, cell.Bottom - 1);
            Check(actual.ToArgb() == Color.FromArgb(217, 228, 245).ToArgb(),
                $"{grid.Name} row {row.Index} must retain the shared light-gray line after selection " +
                $"(actual={actual})");
        }
    }

    private static Bitmap PaintGridWithPartialUpdates(DataGridView grid)
    {
        var image = new Bitmap(grid.ClientSize.Width, grid.ClientSize.Height);
        using var graphics = Graphics.FromImage(image);
        graphics.Clear(Color.Magenta); // Expose any unpainted seams.
        var paint = grid.GetType().GetMethod("OnPaint", PrivateInstance)!;
        using (var full = new PaintEventArgs(graphics, grid.ClientRectangle))
            paint.Invoke(grid, [full]);
        // Repaint narrow strips over retained pixels, as scrolling/selection do.
        foreach (DataGridViewRow row in grid.Rows.Cast<DataGridViewRow>().Where(row => row.Displayed))
        {
            var bounds = grid.GetRowDisplayRectangle(row.Index, true);
            var clip = Rectangle.Intersect(grid.ClientRectangle,
                new Rectangle(0, bounds.Bottom - 2, grid.Width, 4));
            var state = graphics.Save();
            graphics.SetClip(clip);
            using var partial = new PaintEventArgs(graphics, clip);
            paint.Invoke(grid, [partial]);
            graphics.Restore(state);
        }
        return image;
    }

    private static void CaptureExecutionRepaint(MainForm form, DataGridView grid, string directory, string state)
    {
        var tabs = Field<TabControl>(form, "MainTabs");
        var oldPage = tabs.SelectedIndex;
        var oldSize = form.Size;
        form.Size = new Size(2300, 1400);
        tabs.SelectedIndex = 1;
        Application.DoEvents();
        CheckWheelAcrossGrid(grid);
        CheckWholeCellCheckboxClick(grid, "LocalAccess");
        CheckGridPaintPreservesGraphicsState(grid);
        CheckMergedInteriorsAreUnlined(grid, "PermissionArea", "PermissionScope");
        foreach (var column in new[] { "Principal", "LocalAccess", "RemoteAccess", "LocalLaunch", "PermissionStatus" })
            CheckVisibleGridLinesUseThemeColor(grid, column);
        using (var image = CaptureGridBitmap(grid))
            image.Save(Path.Combine(directory, $"execution-repaint-{state}.png"));
        var protocols = Field<DataGridView>(form, "ProtocolsGrid");
        CheckWheelAcrossGrid(protocols);
        if (protocols.Rows.Count > 0) CheckWholeCellCheckboxClick(protocols, "ProtocolSelected");
        CheckGridPaintPreservesGraphicsState(protocols);
        CheckVisibleGridLinesUseThemeColor(protocols, "ProtocolName");
        using (var image = CaptureGridBitmap(protocols))
            image.Save(Path.Combine(directory, $"protocol-repaint-{state}.png"));
        for (var rowIndex = 0; rowIndex < protocols.Rows.Count; rowIndex++)
        {
            protocols.FirstDisplayedScrollingRowIndex = rowIndex;
            var cell = protocols.Rows[rowIndex].Cells["ProtocolSelected"];
            var originalValue = cell.Value;
            protocols.CurrentCell = cell;
            foreach (var isChecked in new[] { false, true })
            {
                cell.Value = isChecked;
                Application.DoEvents();
                CheckGridPaintPreservesGraphicsState(protocols);
                foreach (var column in protocols.Columns.Cast<DataGridViewColumn>().Where(column => column.Visible))
                    CheckVisibleGridLinesUseThemeColor(protocols, column.Name);
            }
            cell.Value = originalValue;
            using var image = CaptureGridBitmap(protocols);
            image.Save(Path.Combine(directory, $"protocol-scrolled-row-{rowIndex}-{state}.png"));
        }
        if (protocols.Rows.Count > 0) protocols.FirstDisplayedScrollingRowIndex = 0;
        protocols.CurrentCell = null;
        protocols.ClearSelection();
        grid.FirstDisplayedScrollingRowIndex = Math.Min(8, grid.Rows.Count - 1);
        Application.DoEvents();
        CheckMergedInteriorsAreUnlined(grid, "PermissionArea", "PermissionScope");
        CheckVisibleGridLinesUseThemeColor(grid, "Principal");
        using (var image = CaptureGridBitmap(grid))
            image.Save(Path.Combine(directory, $"execution-scrolled-{state}.png"));
        grid.FirstDisplayedScrollingRowIndex = 0;
        form.Size = oldSize;
        tabs.SelectedIndex = oldPage;
        Application.DoEvents();
    }

    private static void CheckWholeCellCheckboxClick(DataGridView grid, string columnName)
    {
        // Keep TCP enabled while testing another protocol; the existing last-
        // protocol guard intentionally rejects disabling the sole selection.
        var rowIndex = columnName == "ProtocolSelected" && grid.Rows.Count > 1 ? 1 : 0;
        var cell = grid.Rows[rowIndex].Cells[columnName];
        var original = cell.Value;
        grid.FirstDisplayedScrollingRowIndex = 0;
        var bounds = grid.GetCellDisplayRectangle(cell.ColumnIndex, rowIndex, false);
        foreach (var point in new[]
        {
            new Point(bounds.Left + 3, bounds.Top + 3),
            new Point(bounds.Right - 3, bounds.Bottom - 3),
            new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2)
        })
        {
            foreach (var button in new[] { MouseButtons.Right, MouseButtons.Left, MouseButtons.Left })
            {
                var before = cell.Value is true;
                SendGridClick(grid, point, button);
                Application.DoEvents();
                Check((cell.Value is true) == (button == MouseButtons.Left ? !before : before),
                    $"{grid.Name}: {button} click at {point} must toggle exactly once only for left clicks");
            }
        }
        // Read-only checkbox cells must retain their value even with an expanded hit target.
        cell.ReadOnly = true;
        var center = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
        SendGridClick(grid, center, MouseButtons.Left);
        Check(Equals(cell.Value, original), $"{grid.Name}: read-only checkbox must not toggle");
        cell.ReadOnly = false;
        cell.Value = original;
        grid.CurrentCell = null;
        grid.ClearSelection();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendGridMouseMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);

    private static void SendGridClick(DataGridView grid, Point point, MouseButtons button)
    {
        var position = (IntPtr)((point.Y << 16) | (point.X & 0xffff));
        SendGridMouseMessage(grid.Handle, 0x0200, IntPtr.Zero, position);
        SendGridMouseMessage(grid.Handle, button == MouseButtons.Left ? 0x0201u : 0x0204u,
            (IntPtr)(button == MouseButtons.Left ? 1 : 2), position);
        SendGridMouseMessage(grid.Handle, button == MouseButtons.Left ? 0x0202u : 0x0205u, IntPtr.Zero, position);
    }

    private static Bitmap CaptureGridBitmap(DataGridView grid)
    {
        var image = new Bitmap(grid.ClientSize.Width, grid.ClientSize.Height);
        grid.DrawToBitmap(image, grid.ClientRectangle);
        return image;
    }

    private static void CheckWheelAcrossGrid(DataGridView grid)
    {
        if (grid.Rows.Count <= grid.DisplayedRowCount(false)) return;
        var wheel = typeof(DataGridView).GetMethod("OnMouseWheel", PrivateInstance)!;
        foreach (var point in new[]
        {
            new Point(10, 10), // Header.
            new Point(10, grid.ColumnHeadersHeight + 10), // Merged cell / checkbox.
            new Point(grid.Width / 2, grid.Height / 2), // Body.
            new Point(grid.Width - 5, grid.Height - 5) // Far edge / empty area.
        })
        {
            grid.FirstDisplayedScrollingRowIndex = 0;
            wheel.Invoke(grid, [new HandledMouseEventArgs(MouseButtons.None, 0, point.X, point.Y, -120)]);
            Check(grid.FirstDisplayedScrollingRowIndex > 0,
                $"{grid.Name}: wheel down at {point} must scroll table content");
            wheel.Invoke(grid, [new HandledMouseEventArgs(MouseButtons.None, 0, point.X, point.Y, 120)]);
            Check(grid.FirstDisplayedScrollingRowIndex == 0,
                $"{grid.Name}: wheel up at {point} must restore the first row");
        }
    }

    private static void CheckCloseHoverAffectsOnlyCloseGlyph(MainForm form)
    {
        var chrome = Field<Control>(form, "_windowChrome");
        var slot = chrome.Width / 3;
        var centerY = chrome.Height / 2;
        chrome.GetType().GetMethod("OnMouseMove", PrivateInstance)!
            .Invoke(chrome, [new MouseEventArgs(MouseButtons.None, 0, chrome.Width - 2, centerY, 0)]);
        using var image = new Bitmap(chrome.Width, chrome.Height);
        chrome.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
        var minimize = image.GetPixel(slot / 2, centerY + 3);
        var maximize = image.GetPixel(slot + slot / 2 - 4, centerY - 4);
        var close = image.GetPixel(slot * 2 + slot / 2 - 4, centerY - 4);
        Check(minimize.ToArgb() == Color.FromArgb(15, 29, 55).ToArgb()
              && maximize.ToArgb() == Color.FromArgb(15, 29, 55).ToArgb()
              && close.ToArgb() == Color.White.ToArgb(),
            $"close hover must whiten only the close glyph (min={minimize}; max={maximize}; close={close})");
        chrome.GetType().GetMethod("OnMouseLeave", PrivateInstance)!.Invoke(chrome, [EventArgs.Empty]);
    }

    private static bool IsBundledIcon(Control control) => control.GetType().Name == "AppIconControl";

    private static string BundledIconName(Control control) => Convert.ToString(
        control.GetType().GetProperty("Icon", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic)?.GetValue(control)) ?? string.Empty;

    private static int BundledIconSize(Control control) => Convert.ToInt32(
        control.GetType().GetProperty("IconSize", System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic)?.GetValue(control));
}
