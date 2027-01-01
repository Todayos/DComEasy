using DComEasy.App;
using DComEasy.App.Monitoring;
using DComEasy.Core.Common;
using DComEasy.Core.Configuration;
using DComEasy.Core.Connections;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;
using DComEasy.Core.Monitoring;
using static DComEasy.Core.Common.BackendText;

internal static partial class Program
{
    private static void CheckTroubleshootingGuides(string? screenshots = null)
    {
        var previous = UiText.Culture.Name;
        try
        {
            using var form = new NonActivatingMainForm
            {
                StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000),
                Size = new Size(1668, 948), ShowInTaskbar = false
            };
            form.Show();
            Application.DoEvents();
            var tabs = Field<TabControl>(form, "MainTabs");
            tabs.SelectedIndex = 0;
            SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), "zh-CN");
            CheckModalBackdrops(form);
            var grid = Field<DataGridView>(form, "InspectionGrid");
            var stopped = new InspectionItem("OPCEnum", B("Opc.Service"), B("State.InstalledStopped"),
                InspectionStatus.Warning, B("Opc.StartRecommended")) { RequiredValueText = B("Opc.ServiceRequirement") };
            var items = Snapshot().Items.Where(i => i.NameText?.Key != "Backend.Opc.Service").Append(stopped).ToArray();
            form.ShowInspection(new(DateTimeOffset.Now, items) { DcomRolePermissions = CompletePermissionMatrix() });
            Application.DoEvents();
            var detail = grid.Rows[grid.RowCount - 1].Cells["InspectionDetail"];
            Check(detail.Tag is not null, "stopped service must have an action");
            Check(Equals(detail.Value, "启动服务") && detail.ToolTipText.Contains("启动 OPCEnum 服务"), "the suggestion itself is the link, with no arrow in the copied text");
            Check(grid.Rows.Cast<DataGridViewRow>().Where(r => r.Tag is InspectionItem { Status: InspectionStatus.Passed })
                .All(r => r.Cells["InspectionDetail"].Tag is null), "successful checks must not have a guide");
            grid.CurrentCell = grid.Rows[detail.RowIndex].Cells["InspectionName"];
            grid.ContextMenuStrip!.Show(grid, new Point(8, 8));
            Application.DoEvents();
            Check(grid.ContextMenuStrip.Items.Find("OpenWindowsServices", false).Single().Visible,
                "the discovery service must expose Windows Services under its functional name");
            grid.ContextMenuStrip.Close();
            Capture(form, "inspection");
            VerifyClick(detail, "services.msc", "OPCEnum", "service");
            VerifyDrag(detail);
            VerifyDialog(() => grid.GetType().GetMethod("ProcessDialogKey", PrivateInstance)!.Invoke(grid, [Keys.Enter]),
                "services.msc", "OPCEnum", "service-keyboard");
            foreach (var (state, status, expected) in new[]
            {
                ("ServiceDisabled", InspectionStatus.Failed, "Disabled"),
                ("ServiceMissing", InspectionStatus.Failed, "Components"),
                ("Running", InspectionStatus.Passed, "")
            })
            {
                form.ShowInspection(new(DateTimeOffset.Now, [stopped with { ValueText = B("State." + state), Status = status }]));
                Check((grid.Rows[0].Cells["InspectionDetail"].Tag?.ToString() ?? "") == expected, "service " + state);
            }

            tabs.SelectedIndex = 1;
            VerifyRepairSummary();
            form.ShowLocalizedUserStatus(() => "密码已过期", false, false, errorStage: "user.must-change-password",
                details: () => "user.must-change-password 1330");
            var userGuide = Field<LinkLabel>(form, "_userGuide");
            Check(userGuide.LinkBehavior == LinkBehavior.NeverUnderline && !userGuide.Text.Contains('›'),
                "guide links should use plain blue text");
            Check(userGuide.Visible, "expired password guide is visible");
            VerifyDialog(() => RaiseLink(userGuide), null, "新密码", "password");
            form.ShowLocalizedUserStatus(() => "验证成功", false, true);
            Check(!userGuide.Visible, "user guidance must clear on success");

            tabs.SelectedIndex = 2;
            var failure = new ConnectionProbeResult(false, ProbeStage.DcomActivation, TimeSpan.Zero,
                "0x80070005", B("Probe.AccessDenied"), ErrorConfidence.Confirmed, B("Probe.AccessCheck"));
            form.ShowProbeResult(failure);
            var connectionLink = Field<LinkLabel>(form, "_connectionActionLink");
            Check(connectionLink.Visible, "an actionable failure should offer steps independently of saved history");
            var report = Field<RichTextBox>(form, "ConnectionLogTextBox");
            var lastLine = report.GetPositionFromCharIndex(report.TextLength - 1);
            var gap = connectionLink.PointToScreen(Point.Empty).Y - report.PointToScreen(lastLine).Y;
            Check(gap <= report.Font.Height * 3, "a short report must keep its troubleshooting link beside the content");
            RecordProbe(form, failure);
            VerifyDialog(() => RaiseLink(connectionLink), null, "DCOM", "connection-access");
            Check(Field<TabControl>(form, "_connectionResultsTabs").SelectedIndex == 0
                && Field<RichTextBox>(form, "ConnectionLogTextBox").Text.Contains("0x80070005"),
                "troubleshooting stays with the current result");
            form.ShowProbeResult(failure with { Success = true });
            Check(!connectionLink.Visible, "connection link must clear on success");

            tabs.SelectedIndex = 3;
            Field<TextBox>(form, "NetworkHostTextBox").Text = "192.168.100.2";
            var network = Field<DataGridView>(form, "NetworkGrid");
            var checks = new InspectionItem[]
            {
                new(B("Network.Target", "192.168.100.2"), "Ping", B("Probe.PingNoReply", "TimedOut"), InspectionStatus.Warning, null),
                new(B("Network.Target", "192.168.100.2"), "TCP 135", B("Probe.EndpointMapperPortFailed", 135, B("Probe.PortTimeout")),
                    InspectionStatus.Failed, B("Probe.EndpointMapperCheck")),
                new(B("Network.Target", "192.168.100.2"), B("Network.Rpc"), B("Network.RpcNoTcp"),
                    InspectionStatus.Information, null)
            };
            var itemsField = typeof(MainForm).GetField("_networkItems", PrivateInstance)!;
            typeof(MainForm).GetField("_networkCheckedAt", PrivateInstance)!.SetValue(form, DateTime.Now);
            foreach (var language in new[] { "zh-CN", "en-US" })
            {
                UiText.Select(language);
                itemsField.SetValue(form, checks);
                typeof(MainForm).GetMethod("RenderNetworkResults", PrivateInstance)!.Invoke(form, null);
                typeof(MainForm).GetMethod("NetworkNotice", PrivateInstance)!.Invoke(form,
                    [LocalizedText.Resource("App.Network.Checked", AsText("192.168.100.2"), AsText(135)), false]);
                Application.DoEvents();
                Check(network.Rows[0].Cells["NetworkDetail"].Tag is not null, "unanswered ping needs TCP guidance");
                Capture(form, "network-" + language);
                VerifyClick(network.Rows[1].Cells["NetworkDetail"], "resmon", "135", "tcp-" + language);
                Check(network.Rows[2].Cells["NetworkDetail"].Tag is null, "skipped RPC must not report a separate failure");
                var denied = B("Network.RpcDenied", "0x00000005");
                itemsField.SetValue(form, new InspectionItem[]
                {
                    new(B("Network.Target", "192.168.100.2"), B("Network.Rpc"), denied,
                        InspectionStatus.Failed, B("Network.RpcHelp")),
                    checks[0],
                    new(B("Network.Target", "192.168.100.2"), "TCP 135", B("Probe.PortOpen"), InspectionStatus.Passed, null)
                });
                typeof(MainForm).GetMethod("RenderNetworkResults", PrivateInstance)!.Invoke(form, null);
                typeof(MainForm).GetMethod("NetworkNotice", PrivateInstance)!.Invoke(form,
                    [LocalizedText.Resource("App.Network.RpcSummary", denied, AsText("192.168.100.2")), false]);
                Application.DoEvents();
                Check(Field<TextBox>(form, "_networkNotice").Text.Contains("0x00000005"), "keep the RPC error code");
                Capture(form, "rpc-denied-" + language);
                VerifyClick(network.Rows[0].Cells["NetworkDetail"], "services.msc", "RPC", "rpc-" + language);
                foreach (var topic in Enum.GetNames(detail.Tag!.GetType()))
                foreach (var section in new[] { "Title", "Problem", "Steps", "Verify" })
                {
                    var text = UiText.Get($"App.Guide.{topic}.{section}");
                    Check(text.Length > 0 && !text.StartsWith("[App.Guide."), $"{language} {topic} {section} missing");
                }
            }

            void VerifyRepairSummary()
            {
                var box = Field<TextBoxBase>(form, "ConfigurationPlanTextBox");
                var repairs = Field<DataGridView>(form, "EnvironmentRepairGrid");
                var matrix = CompletePermissionMatrix();
                var sample = Snapshot() with
                {
                    DcomRolePermissions = matrix, DcomConfigurationPermissions = matrix,
                    DcomProtocols = [new("ncacn_ip_tcp", "面向连接的 TCP/IP", true), new("ncacn_np", "命名管道", false)],
                    Items = [
                        new(B("Category.CurrentUser"), B("Inspection.RunUser"), @"DEMO\Administrator",
                            InspectionStatus.Information, B("Identity.Sid", "S-1-5-21-…-500")) { RequiredValueText = B("Inspection.RunUserRequirement") },
                        new("DCOM", B("Dcom.Authentication"), B("Authentication.None"), InspectionStatus.Information,
                            B("Dcom.AuthenticationDetail")) { RequiredValueText = B("Dcom.AuthenticationRequirement") },
                        new("DCOM", B("Dcom.Protocols"), "ncacn_ip_tcp", InspectionStatus.Passed,
                            B("Dcom.ProtocolsReady")) { RequiredValueText = B("Dcom.ProtocolRequirement") },
                        new("OPCEnum", B("Opc.Version"), "3.1.4.132", InspectionStatus.Passed,
                            B("Opc.VersionReady")) { RequiredValueText = B("Opc.VersionRequirement") },
                        new("OPCEnum", B("Opc.Registration"), @"C:\Windows\SysWOW64\OpcEnum.exe", InspectionStatus.Passed,
                            B("Opc.RegistrationReady")) { RequiredValueText = B("Opc.RegistrationRequirement") },
                        stopped,
                        new("OPC DLL", "gbda_aut.dll", B("Dll.Ready"), InspectionStatus.Passed, B("Dll.ReadyAdvice")) { RequiredValueText = B("Dll.Requirement") },
                        new("OPC DLL", "OPCDAAuto.dll", B("Dll.Ready"), InspectionStatus.Passed, B("Dll.ReadyAdvice")) { RequiredValueText = B("Dll.Requirement") }
                    ]
                };
                tabs.SelectedIndex = 0;
                form.ShowInspection(sample);
                form.SetBusy(false);
                Application.DoEvents();
                Check(grid.DisplayedRowCount(false) == 8, $"all eight checks must fit, grid height {grid.Height}");
                string[] Names() => grid.Rows.Cast<DataGridViewRow>().Skip(3)
                    .Select(row => row.Cells["InspectionName"].Value!.ToString()!).ToArray();
                Check(Names().SequenceEqual(["核心组件版本", "发现接口注册（32 位）", "服务器发现服务", "Graybox", "OPC Foundation"]),
                    "functional check names on first render");
                void CheckInterfaceLabels(string graybox, string foundation)
                {
                    foreach (var (index, label, file) in new[] { (6, graybox, "gbda_aut.dll"), (7, foundation, "OPCDAAuto.dll") })
                    {
                        var row = grid.Rows[index];
                        Check(row.Tag is InspectionItem item && item.Name == file
                            && UiText.Render(OpcDisplay.For(item)!.Tooltip) == label
                            && row.Cells["InspectionName"].ToolTipText.StartsWith(label + "\n", StringComparison.Ordinal)
                            && row.Cells.Cast<DataGridViewCell>().All(cell => !cell.ToolTipText.Contains(".dll", StringComparison.OrdinalIgnoreCase)),
                            "keep DLL filenames internal in the grid and detail heading");
                    }
                }
                void CheckReadFailure(string status, string explanation)
                {
                    form.ShowInspection(sample with
                    {
                        Items = sample.Items.Select(item => item.CategoryId == "OPC DLL"
                            ? new InspectionItem("OPC DLL", item.Name, B("State.ReadFailed"),
                                InspectionStatus.ReadFailed, B("Dll.ReadAdvice"))
                            : item).ToArray()
                    });
                    foreach (var index in new[] { 6, 7 })
                    {
                        var vendor = grid.Rows[index].Cells["InspectionName"].Value!.ToString()!;
                        VerifyDialog(() => typeof(MainForm).GetMethod("OpenInspectionEvidenceDetail", PrivateInstance)!
                            .Invoke(form, [index]), null, explanation, $"read-{index}-{UiText.Culture.Name}", dialog =>
                        {
                            var text = Descendants(dialog).OfType<RichTextBox>().Single().Text;
                            Check(text.Split(status).Length == 2 && text.Contains(vendor)
                                && text.Contains(UiText.Render(B("Dll.ReadAdvice")))
                                && !text.Contains(".dll", StringComparison.OrdinalIgnoreCase),
                                $"{vendor} {UiText.Culture.Name}: one read failure status and actionable advice");
                        });
                    }
                    form.ShowInspection(sample);
                }
                CheckInterfaceLabels("OPC DA 自动化访问 · Graybox 自动化接口", "OPC DA 自动化访问 · OPC Foundation 自动化接口");
                CheckReadFailure("读取失败", "文件版本和注册状态");
                SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), "en-US");
                Check(Names().SequenceEqual(["Core component version", "Discovery interface registration (32-bit)",
                    "Server discovery service", "Graybox", "OPC Foundation"]), "functional check names in English");
                CheckInterfaceLabels("OPC DA Automation Access · Graybox Automation interface",
                    "OPC DA Automation Access · OPC Foundation Automation interface");
                CheckReadFailure("Read failed", "file version and registration status");
                SelectLanguage(Field<Control>(form, "LanguageSelectorControl"), "zh-CN");
                Capture(form, "diagnosis-full");
                var fullSize = form.Size;
                form.Size = new Size(1180, 760);
                Application.DoEvents();
                Check(grid.DisplayedRowCount(false) == 8, $"all eight checks must fit at compact size, grid height {grid.Height}");
                Capture(form, "diagnosis-small");
                tabs.SelectedIndex = 1;
                Application.DoEvents();
                Check(repairs.Rows.Count == 1 && repairs[0, 0].Value is false, "only stopped service should be offered");
                repairs[0, 0].Value = true;
                Check(form.SelectedRepairs == EnvironmentRepair.StartOpcEnum && form.GetBasicConfigurationRequest().Protocols is null
                    && box.Text.Contains("保持不变"), "only start the selected service and leave protocols alone");
                Application.DoEvents();
                var protocols = Field<DataGridView>(form, "ProtocolsGrid");
                Check(protocols.DisplayedRowCount(false) == 2 && repairs.DisplayedRowCount(false) == 1,
                    $"show protocol and repair rows at compact size, grid heights {protocols.Height} and {repairs.Height}");
                Capture(form, "execution-small");
                form.Size = fullSize;
                Application.DoEvents();
                Check(protocols.DisplayedRowCount(false) == 2 && repairs.DisplayedRowCount(false) == 1,
                    $"show all protocol and repair rows, grid heights {protocols.Height} and {repairs.Height}");
                Capture(form, "execution-full");
                repairs[0, 0].Value = false;
                var roles = CompletePermissionMatrix();
                roles[0] = Snapshot().DcomConfigurationPermissions[0];
                var snapshot = Snapshot() with
                {
                    DcomRolePermissions = roles, DcomConfigurationPermissions = roles,
                    Items = [stopped, new("OPC DLL", "OPCDAAuto.dll", B("Dll.Missing"), InspectionStatus.Failed, B("Dll.InstallAdvice")),
                        new("OPC DLL", "gbda_aut.dll", B("Dll.Invalid"), InspectionStatus.Failed, B("Dll.PayloadAdvice")),
                        new(B("Category.OpcUser"), "opc_test", B("User.MustChange"), InspectionStatus.Failed, null),
                        new(B("OpcSecurity.Category"), "evidence", "text", InspectionStatus.Unverified, null)]
                };
                form.ShowInspection(snapshot);
                form.SetBusy(false);
                Application.DoEvents();
                Check(Equals(repairs[1, 0].Value, "服务器发现服务") && Equals(repairs[1, 1].Value, "OPC Foundation"), "short names in repair grid");
                Check(form.SelectedRepairs == EnvironmentRepair.None && repairs.Rows.Count == 2 && form.GetSelectedPermissions().Count == 0, "diagnosis must not opt in to changes");
                Check(box.Text.Contains("服务器发现服务") && box.Text.Contains("OPC Foundation") && box.Text.Contains("未选择")
                    && box.Text.Contains("Administrators") && !box.Text.Contains("evidence"), "show repairable issues and role gaps");
                Check(box.Text.Contains("需手动处理") && box.Text.IndexOf("Graybox") > box.Text.IndexOf("需手动处理")
                    && box.Text.Contains("opc_test"), "bad installers and account errors require manual attention");
                Capture(form, "repair-draft");
                var access = Field<DataGridView>(form, "PermissionsGrid").Rows.Cast<DataGridViewRow>()
                    .First(row => row.Cells["Sid"].Value?.ToString() == roles[0].Sid.Value).Cells["LocalAccess"];
                Check(box.Text.Contains("缺少本地访问"), "identify the specific missing right");
                access.Value = true;
                Check(box.Text.Contains("已编辑") && !box.Text.Contains("缺少本地访问"), "reflect permission choices");
                access.Value = false;
                Check(!box.Text.Contains("已编辑") && box.Text.Contains("缺少本地访问"), "refresh after reverting a permission");
                Field<Button>(form, "ConfigurationTemplateButton").PerformClick();
                Check(!box.Visible, "the template tab hides the change list");
                form.ShowPlan(new ConfigurationPlan(Guid.NewGuid(), DateTimeOffset.UtcNow, null!, null!, []));
                Check(box.Visible, "preview must bring the change list back into view");
                Check(box.Text.Contains("服务器发现服务") && box.Text.Contains("未列入计划"), "empty preview must not mask outstanding items");
                repairs[0, 0].Value = true;
                Check(box.Text.Contains("启动 OPCEnum 服务") && box.Text.Contains("服务器发现服务") && !box.Text.Contains("无需更改"),
                    "opting in must update the list and invalidate the preview");
                repairs[0, 1].Value = true;
                Check(form.SelectedRepairs == (EnvironmentRepair.StartOpcEnum | EnvironmentRepair.OpcDaAuto),
                    "combine just the checked repairs");
                var language = Field<Control>(form, "LanguageSelectorControl");
                SelectLanguage(language, "en-US");
                Check(box.Text.Contains("OPC server discovery service") && !box.Text.Contains("已勾选")
                    && box.Text.Contains("Manual") && box.Text.Contains("Local Access")
                    && repairs.Columns[0].HeaderText == "Select", "localize the whole repair summary");
                Capture(form, "repair-en");
                SelectLanguage(language, "zh-CN");
                form.ShowPlan(new ConfigurationPlan(Guid.NewGuid(), DateTimeOffset.UtcNow, null!, null!,
                    [new PlannedChange("OPC Core Components", B("Configuration.CoreTarget"), B("Opc.StartPlan"), false)]));
                Check(box.Text.Contains("等待确认运行") && box.Text.Contains("opc_test")
                    && box.Text.Contains("未列入计划") && box.Text.Contains("OPC Foundation"),
                    "separate actual changes from manual follow-up and omitted diagnostics");
                Capture(form, "repair-preview");
                const string path = @"C:\Windows\SysWOW64\OPCDAAuto.dll";
                form.ShowPlan(new ConfigurationPlan(Guid.NewGuid(), DateTimeOffset.UtcNow, null!, null!,
                    [new PlannedChange("OPC Core Components", B("Configuration.CoreTarget"), B("Opc.StartPlan"), false),
                     new PlannedChange("DLL", path, B("Configuration.ReplaceDll"), true)]));
                Check(box.Text.Contains("OPC Foundation 自动化接口") && box.Text.Contains(path)
                    && !box.Text.Contains("未列入计划"), "match a selected interface by its actual target file");
                form.ShowPlan(new ConfigurationPlan(Guid.NewGuid(), DateTimeOffset.UtcNow, null!, null!,
                    [new PlannedChange("DLL", "other.dll", B("Configuration.CopyDll"), false)]));
                Check(box.Text.Contains("other.dll") && box.Text.IndexOf("OPC Foundation") > box.Text.IndexOf("未列入计划")
                    && box.Text.Contains("未列入计划"), "an unknown file does not cover a known interface");
                repairs[0, 1].Value = false;
                Field<TextBox>(form, "UserNameTextBox").Text = "sample-user";
                Field<TextBox>(form, "PasswordTextBox").Text = "sample-password";
                var draft = form.CaptureConfigurationTemplateDraft(DateTimeOffset.UtcNow, "2.1.1");
                Check(draft.SelectedRepairs == EnvironmentRepair.StartOpcEnum, "save the selected repair only");
                repairs[0, 0].Value = false;
                form.ApplyConfigurationTemplateDraft(draft);
                Check(form.SelectedRepairs == EnvironmentRepair.StartOpcEnum && repairs[0, 1].Value is false,
                    "import must not opt into unselected repairs");
                form.ApplyConfigurationTemplateDraft(draft with { SelectedRepairs = null });
                Check(form.SelectedRepairs == (EnvironmentRepair.StartOpcEnum | EnvironmentRepair.OpcDaAuto),
                    "legacy repair option maps to the available repairs");
                repairs[0, 0].Value = repairs[0, 1].Value = false;
                form.ConfigurationApplied(true);
                form.ShowExecutionResult(new ConfigurationRunResult(Guid.NewGuid(), true, []));
                form.ShowInspection(Snapshot() with { DcomRolePermissions = CompletePermissionMatrix() });
                Check(Field<Label>(form, "_planHeading").Text.Contains("本次选择执行成功")
                    && !box.Text.Contains("opc_test") && !box.Text.Contains("等待确认运行"),
                    "refresh after execution must retain results and remove resolved warnings");
            }

            void Capture(Form target, string name)
            {
                if (string.IsNullOrEmpty(screenshots)) return;
                Directory.CreateDirectory(screenshots);
                using var bitmap = new Bitmap(target.Width, target.Height);
                target.DrawToBitmap(bitmap, new Rectangle(Point.Empty, target.Size));
                bitmap.Save(Path.Combine(screenshots, name + ".png"));
            }

            void VerifyClick(DataGridViewCell cell, string command, string expected, string name)
            {
                var owner = cell.DataGridView!;
                var selected = owner.CurrentCell;
                var scroll = owner.FirstDisplayedScrollingRowIndex;
                var box = owner.GetCellDisplayRectangle(cell.ColumnIndex, cell.RowIndex, true);
                var x = box.Left + cell.InheritedStyle.Padding.Left + 16;
                var y = box.Top + box.Height / 2;
                var hint = UiText.Culture.Name == "zh-CN" ? "点击查看步骤" : "Click to view steps";
                var tips = Field<System.ComponentModel.IContainer>(form, "components").Components.OfType<ToolTip>();
                bool HasHint() => tips.Any(t => t.GetToolTip(owner)?.StartsWith(hint, StringComparison.Ordinal) == true);
                Mouse(owner, "OnMouseMove", box.Right - 30, y, MouseButtons.None);
                Check(owner.Cursor != Cursors.Hand && !HasHint(), name + " no second link in blank space");
                Mouse(owner, "OnMouseMove", x, y, MouseButtons.None);
                Check(owner.Cursor == Cursors.Hand, name + " suggestion text must have a hand cursor");
                Check(HasHint(), name + " real grid tooltip must explain that clicking opens steps");
                if (name == "service") Capture(form, "service-hover");
                Mouse(owner, "OnMouseMove", box.Right - 30, y, MouseButtons.None);
                Check(!HasHint(), name + " empty space must not advertise an action");
                using var g = owner.CreateGraphics();
                var width = g.MeasureString(Convert.ToString(cell.Value), cell.InheritedStyle.Font!,
                    int.MaxValue, StringFormat.GenericTypographic).Width;
                var afterText = box.Left + cell.InheritedStyle.Padding.Left + (int)Math.Ceiling(width) + owner.LogicalToDeviceUnits(9);
                Mouse(owner, "OnMouseMove", afterText, y, MouseButtons.None);
                Check(owner.Cursor != Cursors.Hand && !HasHint(), name + " removed arrow must leave no empty click target");
                Mouse(owner, "OnMouseMove", x, y, MouseButtons.None);
                VerifyDialog(() =>
                {
                    Mouse(owner, "OnMouseDown", x, y);
                    Mouse(owner, "OnMouseUp", x, y);
                }, command, expected, name);
                Check(owner.CurrentCell == selected && owner.FirstDisplayedScrollingRowIndex == scroll,
                    name + " must preserve selection and scroll position");
            }

            static void Mouse(DataGridView owner, string method, int x, int y, MouseButtons button = MouseButtons.Left) =>
                owner.GetType().GetMethod(method, PrivateInstance)!.Invoke(owner,
                    [new MouseEventArgs(button, 1, x, y, 0)]);

            void VerifyDrag(DataGridViewCell cell)
            {
                var owner = cell.DataGridView!;
                var box = owner.GetCellDisplayRectangle(cell.ColumnIndex, cell.RowIndex, true);
                var x = box.Left + cell.InheritedStyle.Padding.Left;
                var y = box.Top + box.Height / 2;
                form.BeginInvoke(() =>
                {
                    if (form.OwnedForms.FirstOrDefault(f => f.Modal) is not { } unexpected) return;
                    unexpected.Close();
                    Failures.Add("drag-selecting a suggestion must not open a guide");
                });
                Mouse(owner, "OnMouseDown", x + 1, y);
                Mouse(owner, "OnMouseMove", box.Right - 10, y);
                Mouse(owner, "OnMouseUp", box.Right - 10, y);
                Application.DoEvents();
                Check(owner.CurrentCell == cell && owner.GetClipboardContent()?.GetText() == "启动服务",
                    "dragging must copy only the original suggestion");
            }

            void VerifyDialog(Action click, string? command, string expected, string name, Action<Form>? verify = null)
            {
                var opened = false;
                form.BeginInvoke(() =>
                {
                    var dialog = form.OwnedForms.SingleOrDefault(f => f.Modal);
                    if (dialog is null) return;
                    try
                    {
                        opened = true;
                        CheckBackdrop(form, dialog);
                        var controls = Descendants(dialog).ToArray();
                        if (command is not null)
                            Check(controls.OfType<TextBox>().Any(t => t.ReadOnly && t.Text == command), name + " command");
                        Check(controls.OfType<Button>().Any(b => b.Name == "CopyGuideCommand") == (command is not null),
                            name + " only commands have a copy button");
                        Check(controls.Any(c => c.Text.Contains(expected)), name + " relevant instructions");
                        Check(dialog.CancelButton is not null, name + " dismiss with Esc");
                        verify?.Invoke(dialog);
                        Capture(dialog, name);
                    }
                    catch (Exception exception) { Failures.Add(exception.ToString()); }
                    finally
                    {
                        if (name == "service-keyboard") dialog.CancelButton?.PerformClick();
                        if (dialog.Visible) dialog.Close();
                    }
                });
                click();
                Application.DoEvents();
                Check(opened, name + " guide must open on explicit link click");
                Check(form.OwnedForms.All(f => f.Name != "DialogBackdrop"), name + " backdrop must close with the guide");
            }
        }
        finally { UiText.Select(previous); }
    }

    private static Form? CheckBackdrop(Form parent, Form dialog)
    {
        var shade = parent.OwnedForms.SingleOrDefault(f => f.Name == "DialogBackdrop");
        Check(shade is { Visible: true, Enabled: false, ShowInTaskbar: false, Modal: false, Opacity: >= 0.2 and <= 0.4 }
            && shade.Bounds == parent.RectangleToScreen(parent.ClientRectangle)
            && dialog.Owner == parent && dialog.Modal && dialog.Enabled,
            dialog.GetType().Name + " must dim only its owner and remain interactive");
        return shade;
    }

    private static void CheckModalBackdrops(Form main)
    {
        static Form Create(string type, params object?[] args) => (Form)Activator.CreateInstance(
            typeof(MainForm).Assembly.GetType("DComEasy.App." + type, throwOnError: true)!,
            PrivateInstance, null, args, null)!;

        static void Verify(Form parent, Form dialog, Action? whileOpen = null, bool accept = false)
        {
            using (dialog)
            {
                Form? shade = null;
                dialog.Shown += (_, _) =>
                {
                    try
                    {
                        shade = CheckBackdrop(parent, dialog);
                        whileOpen?.Invoke();
                        if (whileOpen is not null)
                            Check(shade is { Visible: true } && shade == CheckBackdrop(parent, dialog),
                                "the same backdrop must follow its parent while the dialog stays open");
                        if (accept) dialog.AcceptButton!.PerformClick();
                    }
                    catch (Exception exception) { Failures.Add(exception.ToString()); }
                    finally { if (dialog.DialogResult == DialogResult.None) dialog.Close(); }
                };
                var result = dialog.ShowDialog(parent);
                Check(shade is { IsDisposed: true } && parent.OwnedForms.All(f => f.Name != "DialogBackdrop")
                    && result == (accept ? DialogResult.OK : DialogResult.Cancel) && parent.Enabled,
                    dialog.GetType().Name + " must preserve the result and release its backdrop");
            }
        }

        Verify(main, Create("SelectableMessageDialog", "Test", "Test", MessageBoxButtons.YesNo,
            MessageBoxIcon.Question, MessageBoxDefaultButton.Button2, true, null, 204));
        Verify(main, Create("CloseChoiceDialog", false, true));
        Verify(main, Create("Reports.ReportExportDialog", true), accept: true);
        Verify(main, Create("OpcRefreshIntervalDialog", 5));
        var server = new MonitoringServer("test-host", 135, "Test.Opc", null);
        Verify(main, Create("Monitoring.AddToMonitoringTaskDialog", server, Array.Empty<MonitoringTaskDraft>()));
        Verify(main, Create("Monitoring.MonitoringTaskCreationDialog", (object?)null));
        var editor = Create("Monitoring.MonitoringTaskEditorDialog", null, null);
        var session = new MonitoringPointBrowserSession(server, (_, _) => Task.FromResult(new OpcNodeResult([])));
        Verify(main, editor, () =>
        {
            Verify(editor, Create("Monitoring.MonitoringPointPickerDialog", session, Array.Empty<MonitoringPoint>(), 3),
                () => { editor.Left += 10; editor.Width += 20; });
        });
        using var modeless = Create("OpcRefreshIntervalDialog", 5);
        modeless.Show(main);
        Check(main.OwnedForms.All(f => f.Name != "DialogBackdrop"), "a modeless window must not dim its owner");
    }
}
