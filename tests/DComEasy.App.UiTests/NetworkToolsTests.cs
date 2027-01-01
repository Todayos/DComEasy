using DComEasy.Core.Common;
using DComEasy.App;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;
using DComEasy.Core.Network;

internal static partial class Program
{
    private static void CheckNetworkTools(string? screenshotDirectory = null)
    {
        var service = new FakeNetworkTools();
        using var form = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector(), networkTools: service,
            languagePreferencePath: Path.Combine(Path.GetTempPath(), "DComEasy.Firewall.language"),
            initialUiCulture: System.Globalization.CultureInfo.GetCultureInfo("zh-CN"));
        var selector = Field<Control>(form, "LanguageSelectorControl");
        form.Show();
        SelectLanguage(selector, "zh-CN");
        Field<Button>(form, "NetworkNavigationButton").PerformClick();
        Check(Field<TabControl>(form, "MainTabs").SelectedIndex == 3, "network menu must open its independent page");
        var host = Field<TextBox>(form, "NetworkHostTextBox");
        var port = Field<TextBox>(form, "NetworkPortTextBox");
        var tabs = Field<TabControl>(form, "_firewallTabs");
        var first = PortRows(form).Single();
        Check(RowSource(first).ReadOnly && RowSource(first).Text == "192.168.100.1", "display only rules read from the local store");
        var emptyState = Descendants(form).Single(control => control.Name == "NetworkEmptyState");
        var summary = Field<TableLayoutPanel>(form, "_networkSummaryPanel");
        var suggestions = Descendants(form).Single(c => c.Name == "NetworkSuggestion");
        var results = (TableLayoutPanel)summary.Parent!;
        Check(emptyState.Visible && !emptyState.Text.Contains('\n') && !summary.Visible && !suggestions.Visible,
            "only a single empty state should be visible before a check");
        Check(results.GetRowHeights()[0] == 0 && results.GetRowHeights()[2] == 0,
            "the unused summary and advice rows must not reserve space");
        Check(port.Text == "135" && RowPort(first).Text.Contains("135"), "the probe and OPC endpoint mapper must use 135");
        port.Text = "0";
        Field<Button>(form, "NetworkCheckButton").PerformClick();
        Check(summary.Visible && !suggestions.Visible && service.Checks == 0,
            "invalid input should show its error without suggesting remedies for an untested host");
        host.Text = " 192.168.100.2 ";
        Field<TextBox>(form, "NetworkServerTextBox").Clear();
        port.Text = "5000";
        Field<Button>(form, "NetworkCheckButton").PerformClick();
        PumpUntil(() => service.Checks == 1 && !host.ReadOnly, "standalone network check must complete without OPC credentials");
        Check(service.LastHost == "192.168.100.2" && service.LastPort == 5000, "network page must pass its target and chosen port");
        Check(Field<DataGridView>(form, "NetworkGrid").Rows.Count == 2, "network page must display both target and local results");
        Check(!emptyState.Visible, "the empty state must disappear when diagnostic results arrive");
        Check(summary.Visible && suggestions.Visible && results.GetRowHeights()[2] > 0,
            "completed checks must show the summary and all advice");
        var grid = Field<DataGridView>(form, "NetworkGrid");
        void CheckLocalizedResults(string language)
        {
            string[] expected = language == "zh-CN"
                ? ["目标：192.168.100.2", "TCP 5000", "连接成功", "通过", "", "本机", "防火墙", "已启用", "信息", "域策略可能覆盖本机防火墙设置。"]
                : ["Target: 192.168.100.2", "TCP 5000", "Reachable", "Pass", "", "Local", "Firewall", "Enabled", "Info", "Domain policy may override local firewall settings."];
            var actual = grid.Rows.Cast<DataGridViewRow>().SelectMany(r => r.Cells.Cast<DataGridViewCell>())
                .Select(c => Convert.ToString(c.Value));
            Check(service.Checks == 1 && actual.SequenceEqual(expected),
                $"{language}: localize every result cell without running a second check");
        }
        var add = Field<Button>(form, "FirewallAddButton");
        var save = Field<Button>(form, "FirewallOpenButton");
        var addresses = Field<ComboBox>(form, "_firewallAddress");
        var agree = false;
        var reviews = 0;
        using var review = new System.Windows.Forms.Timer { Interval = 30 };
        review.Tick += (_, _) =>
        {
            foreach (var dialog in form.OwnedForms.Where(d => d.Modal).ToArray())
            {
                var button = Descendants(dialog).OfType<Button>().FirstOrDefault(b =>
                    b.DialogResult == (agree ? DialogResult.Yes : DialogResult.No));
                if (button is null) { Check(false, "unexpected firewall dialog"); dialog.Close(); }
                else { reviews++; button.PerformClick(); }
            }
        };
        review.Start();
        void Save()
        {
            save.PerformClick();
            PumpUntil(() => !Field<bool>(form, "_isBusy"), "firewall review must finish");
        }
        Check(!save.Enabled, "no changes on initial load");
        add.PerformClick();
        RowSource(PortRows(form).Last()).Text = "192.168.100.3";
        add.PerformClick();
        RowSource(PortRows(form).Last()).Text = "192.168.100.16/28";
        form.Size = new Size(1536, 1024);
        Application.DoEvents();
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            SelectLanguage(selector, language);
            CheckLocalizedResults(language);
            Check(Field<Label>(form, "_firewallCount").Text == UiText.Get("App.Firewall.After", 3)
                && RowAction(PortRows(form).Last()).Text == UiText.Get("App.Firewall.CancelAdd"),
                $"{language}: keep the actual rule count and translate pending actions");
            if (screenshotDirectory is not null) SaveThemeScreenshot(form, screenshotDirectory, "firewall-opc-" + language);
        }
        addresses.SelectedIndex = 1;
        Check(!PortRows(form).Any() && !save.Enabled, "never carry rules to an unrelated local IP");
        addresses.SelectedIndex = 0;
        Check(PortRows(form).Count() == 3, "address switching must preserve drafts");
        tabs.SelectedIndex = 1;
        Check(PortRows(form).Count() == 1 && !save.Enabled, "custom and OPC rules must be separate");
        add.PerformClick();
        var second = PortRows(form).Last();
        RowSource(second).Text = "192.168.100.10-192.168.100.20";
        RowPort(second).Text = "5000/5010";
        RowProtocol(second).SelectedIndex = 1;
        add.PerformClick();
        var draft = PortRows(form).Last();
        foreach (var language in new[] { "zh-CN", "en-US" })
        {
            SelectLanguage(selector, language);
            CheckLocalizedResults(language);
            Check(Field<Label>(form, "_firewallCount").Text == UiText.Get("App.Firewall.After", 3),
                $"{language}: the rule summary must not revert to the empty state");
            form.Size = new Size(1180, 760);
            Application.DoEvents();
            Check(host.Text == " 192.168.100.2 " && RowPort(second).Text == "5000/5010"
                && RowProtocol(second).SelectedIndex == 1 && RowSource(draft).Text == "",
                "switching language must preserve drafts, ranges and protocols");
            form.Size = new Size(1536, 1024);
            Application.DoEvents();
            if (screenshotDirectory is not null) SaveThemeScreenshot(form, screenshotDirectory, "firewall-" + language);
        }
        SelectLanguage(selector, "zh-CN");
        Save();
        Check(service.Writes == 0 && reviews == 0, "a blank source must block the whole batch before review");
        RowAction(draft).PerformClick();
        Check(PortRows(form).Count() == 2, "cancel add removes only a new row");
        Save();
        Check(service.Writes == 0 && reviews == 1 && !RowSource(second).ReadOnly, "cancel must keep the draft");
        agree = true;
        service.FailWrite = true;
        Save();
        Check(Field<Label>(form, "_firewallCount").Text.Contains("test rule failure") && save.Enabled,
            "display the actual error without losing edits");
        service.FailWrite = false;
        service.PendingWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);
        save.PerformClick();
        PumpUntil(() => service.Writes == 2, "simulated rule write");
        Check(!add.Enabled && !save.Enabled && RowSource(second).ReadOnly && !RowProtocol(second).Enabled,
            "block repeat writes and edits during save");
        service.PendingWrite.SetResult();
        PumpUntil(() => !Field<bool>(form, "_isBusy"), "wait for readback");
        Check(service.Saved.Any(r => r is { Ports: "5000-5010", Protocol: PortProtocol.Udp }) && !save.Enabled,
            "persist the normalized UDP range only");
        Check(service.Checks == 1 && host.Text == " 192.168.100.2 " && port.Text == "5000" && grid.Rows.Count == 2,
            "local saves must preserve the target and its results without launching a probe");
        tabs.SelectedIndex = 0;
        Check(PortRows(form).Count() == 3 && save.Enabled, "saving the other tab must leave OPC drafts intact");
        RowAction(first).PerformClick();
        Check(RowAction(first).Text == UiText.Get("App.Firewall.CancelRemove"), "pending removal must be reversible");
        RowAction(first).PerformClick();
        Save();
        Check(PortRows(form).Count() == 3 && PortRows(form).All(r => RowSource(r).ReadOnly),
            "a second OPC client must keep the first client");
        RowAction(PortRows(form).First()).PerformClick();
        Save();
        Check(service.Saved.Count(r => r.IsOpc) == 2 && service.Saved.Any(r => r.Source == "192.168.100.3"),
            "only remove the selected OPC source");
        form.Size = new Size(1180, 760);
        for (var index = 0; index < 8; index++)
        {
            add.PerformClick();
            RowSource(PortRows(form).Last()).Text = $"192.168.100.{50 + index}";
        }
        Application.DoEvents();
        var lastRow = PortRows(form).Last();
        var rowsHost = Field<Panel>(form, "_firewallRowsHost");
        Check(rowsHost.VerticalScroll.Visible && !rowsHost.HorizontalScroll.Visible
            && rowsHost.RectangleToScreen(rowsHost.ClientRectangle).Contains(lastRow.RectangleToScreen(lastRow.ClientRectangle)),
            "many rules must scroll vertically to the new row without horizontal overflow");
        var server = Field<TextBox>(form, "NetworkServerTextBox");
        Field<TextBox>(form, "HostTextBox").Text = "opc-host";
        Field<Control>(form, "ProgIdTextBox").Text = "Vendor.Sample.1";
        host.Text = "opc-host";
        Check(server.Text == "Vendor.Sample.1", "copy the current target's server without requiring a dynamic port");
        host.Text = "another-host";
        Check(server.Text.Length == 0, "changing machines must clear the previous server");
        server.Text = "Another.Server";
        port.Text = "135";
        service.RpcResponse = "RpcRemote";
        service.Hold = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var check = Field<Button>(form, "NetworkCheckButton");
        check.PerformClick();
        PumpUntil(() => service.Checks == 2, "the network request must reach the service");
        Check(check.Enabled && check.Text == "取消检测" && server.ReadOnly && !Field<bool>(form, "_isBusy"),
            "the active network check must be cancellable without locking the whole client");
        SaveThemeScreenshot(form, screenshotDirectory, "network-cancel-button");
        var writes = service.Writes;
        WithoutModal(form, check.PerformClick);
        PumpUntil(() => !host.ReadOnly, "cancel the active check without waiting for its reply");
        Check(service.CheckToken.IsCancellationRequested && service.Checks == 2 && service.Writes == writes
            && check.Enabled && check.Text == UiText.Get("App.Network.Check") && grid.RowCount == 0
            && !suggestions.Visible && Field<TextBox>(form, "_networkNotice").Text.Contains("已取消"),
            "network cancel must signal the worker, hide stale results and allow retry without writing rules");
        SaveThemeScreenshot(form, screenshotDirectory, "network-cancelled");
        service.Hold.SetResult();
        SelectLanguage(selector, "en-US");
        Check(Field<TextBox>(form, "_networkNotice").Text.Contains("cancelled"), "localize cancelled network status");
        SelectLanguage(selector, "zh-CN");
        check.PerformClick();
        PumpUntil(() => !host.ReadOnly, "wait for the network check to finish");
        Check(grid.RowCount == 3 && grid.Rows[0].Cells["NetworkDetail"].Tag is not null
            && Field<TextBox>(form, "_networkNotice").Text.Contains("未完成"),
            "RPC success alone cannot imply OPC communication without validated credentials");
        service.RpcResponse = "RpcTimeout";
        check.PerformClick();
        PumpUntil(() => !host.ReadOnly, "wait for RPC failure");
        Check(grid.RowCount == 3 && grid.Rows[1].Cells["NetworkValue"].Value?.ToString() == "未检测"
            && grid.Rows[2].Cells["NetworkValue"].Value?.ToString() == "未检测",
            "when RPC fails both OPC checks must be explicitly skipped");
    }

    private static IEnumerable<Control> PortRows(Control form) => Descendants(form).Where(c => c.Name == "FirewallPortRow" && c.Visible);
    private static TextBox RowSource(Control row) => Field<TextBox>(row, "Source");
    private static TextBox RowPort(Control row) => Field<TextBox>(row, "Port");
    private static ComboBox RowProtocol(Control row) => Field<ComboBox>(row, "Protocol");
    private static Button RowAction(Control row) => Field<Button>(row, "Remove");

    private sealed class FakeNetworkTools : INetworkToolsService
    {
        public bool ReferenceResults { get; init; }
        public string? RpcResponse { get; set; }
        public TaskCompletionSource? Hold { get; set; }
        public int Checks { get; private set; }
        public CancellationToken CheckToken { get; private set; }
        public int Writes { get; private set; }
        public string? LastHost { get; private set; }
        public int LastPort { get; private set; }
        public bool FailWrite { get; set; }
        public TaskCompletionSource? PendingWrite { get; set; }
        public List<InboundRule> Saved { get; } = [new("192.168.100.2", "192.168.100.1", PortProtocol.Tcp, null),
            new("192.168.100.2", "192.168.100.1", PortProtocol.Tcp, "4840")];
        public Task<FirewallSnapshot> ReadFirewallAsync(CancellationToken token) =>
            Task.FromResult(new FirewallSnapshot(["192.168.100.2", "192.168.80.1"], Saved.ToArray()));
        public async Task<FirewallSnapshot> ApplyFirewallAsync(IReadOnlyList<FirewallChange> changes, CancellationToken token)
        {
            Writes++;
            if (FailWrite) throw new InvalidOperationException("test rule failure");
            if (PendingWrite is not null) await PendingWrite.Task.WaitAsync(token);
            foreach (var change in changes)
                if (change.Remove) Saved.Remove(change.Rule);
                else Saved.Add(change.Rule);
            return await ReadFirewallAsync(token);
        }
        public async Task<IReadOnlyList<InspectionItem>> InspectAsync(string host, int port, CancellationToken token)
        {
            CheckToken = token;
            Checks++; LastHost = host; LastPort = port;
            if (Hold is not null) await Hold.Task.WaitAsync(token);
            if (RpcResponse is not null)
                return [new(BackendText.B("Network.Target", host), BackendText.B("Network.Rpc"),
                    BackendText.B("Network." + RpcResponse), RpcResponse == "RpcRemote" ? InspectionStatus.Passed : InspectionStatus.Failed,
                    BackendText.B("Network.RpcHelp"))];
            IReadOnlyList<InspectionItem> items = [new(BackendText.B("Network.Target", host), "TCP " + port,
                    BackendText.B("Probe.PortOpen"), InspectionStatus.Passed, null),
                new(BackendText.B("Network.Local"), BackendText.B("Category.Firewall"), BackendText.B("State.Enabled"),
                    InspectionStatus.Information, BackendText.B("Network.FirewallScope"))];
            if (ReferenceResults)
            {
                var local = BackendText.B("Network.Local");
                var target = LocalizedText.Resource("App.Network.Target");
                items = [new(target, BackendText.B("Network.Rpc"), BackendText.B("Network.RpcLocal"),
                        InspectionStatus.Passed, BackendText.B("Network.RpcLocalHint")),
                    new(target, "Ping", "2 ms", InspectionStatus.Passed, null),
                    new(target, "TCP " + port, BackendText.B("Probe.PortOpen"), InspectionStatus.Passed, null),
                    new(local, "TCP " + port, BackendText.B("Network.Listening"), InspectionStatus.Information, null),
                    new(local, "UDP " + port, BackendText.B("State.NotListening"), InspectionStatus.Information, BackendText.B("Network.ListenScope")),
                    new(local, BackendText.B("Category.Firewall"), BackendText.B("State.Enabled"), InspectionStatus.Information, BackendText.B("Firewall.Private")),
                    new(local, BackendText.B("Network.TcpRules", port), BackendText.B("Network.RuleCounts", 2, 0), InspectionStatus.Information, BackendText.B("Network.RuleSummaryHint"))];
            }
            return items;
        }
        public Task<FirewallPortOutcome> OpenLocalPortAsync(FirewallPortRequest request, CancellationToken token) =>
            throw new InvalidOperationException("Do not create unrestricted legacy rules");
    }
}
