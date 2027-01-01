using DComEasy.Core.Common;
using DComEasy.Core.Localization;
using DComEasy.Core.Network;

namespace DComEasy.App;

public partial class MainForm
{
    private bool _loadingFirewall;
    private bool _hasLegacyRules;
    private LocalizedText? _firewallError;

    private bool CurrentRule(FirewallPortRow row) => row.IsOpc == OpcRules && row.LocalIp == _firewallAddress.Text;
    private IEnumerable<FirewallPortRow> CurrentRules() => _firewallRows.Where(CurrentRule);

    private async Task LoadFirewallAsync()
    {
        if (_networkTools is null || _loadingFirewall || _firewallRows.Any(r => r.Saved is null || r.Removing)) return;
        _loadingFirewall = true;
        SetFirewallBusy(true);
        try
        {
            var snapshot = await _networkTools.ReadFirewallAsync(CancellationToken.None);
            if (IsDisposed || Disposing) return;
            var previous = _firewallAddress.Text;
            _firewallAddress.Items.Clear();
            _firewallAddress.Items.AddRange(snapshot.LocalAddresses);
            if (snapshot.LocalAddresses.Length > 0)
                _firewallAddress.SelectedIndex = Math.Max(0, Array.IndexOf(snapshot.LocalAddresses, previous));
            ReloadRules(snapshot, all: true);
        }
        catch (Exception error)
        {
            if (!IsDisposed && !Disposing) FirewallError(error);
        }
        finally
        {
            _loadingFirewall = false;
            if (!IsDisposed && !Disposing) ShowFirewallRows(clearError: false);
        }
    }

    private void ReloadRules(FirewallSnapshot snapshot, bool all)
    {
        _hasLegacyRules = snapshot.HasLegacyRules;
        _firewallRowsHost.SuspendLayout();
        try
        {
            foreach (var row in (all ? _firewallRows : CurrentRules()).ToArray()) DiscardRow(row);
            foreach (var rule in snapshot.Rules)
                if (all || rule.IsOpc == OpcRules && rule.LocalIp == _firewallAddress.Text)
                    CreateRow(rule.LocalIp, rule.IsOpc, rule);
        }
        finally { _firewallRowsHost.ResumeLayout(); }
        ShowFirewallRows();
    }

    private FirewallPortRow CreateRow(string localIp, bool opc, InboundRule? saved = null)
    {
        var row = new FirewallPortRow(localIp, opc, saved);
        _firewallRows.Add(row);
        row.Visible = CurrentRule(row);
        row.Remove.Click += (_, _) =>
        {
            if (row.Saved is null) DiscardRow(row);
            else
            {
                row.Removing = !row.Removing;
                row.RefreshState();
            }
            ShowFirewallRows();
        };
        _firewallRowsHost.Controls.Add(row);
        return row;
    }

    private void DiscardRow(FirewallPortRow row)
    {
        _firewallRows.Remove(row);
        row.Dispose();
    }

    private void AddFirewallDraft()
    {
        var row = CurrentRules().FirstOrDefault(r => r.Saved is null && string.IsNullOrWhiteSpace(r.Source.Text))
            ?? CreateRow(_firewallAddress.Text, OpcRules);
        ShowFirewallRows();
        _firewallRowsHost.ScrollControlIntoView(row);
        row.Source.Focus();
    }

    private void ShowFirewallRows(bool clearError = true)
    {
        if (clearError) _firewallError = null;
        foreach (var row in _firewallRows) row.Visible = CurrentRule(row);
        _firewallEmpty.Visible = !CurrentRules().Any();
        LayoutFirewallRows();
        SetFirewallBusy(_isBusy || _parallelNetworkCheck is not null);
    }

    private void SetFirewallBusy(bool busy)
    {
        busy |= _loadingFirewall;
        var enabled = !busy && _networkTools is not null && _firewallAddress.SelectedIndex >= 0;
        _firewallAddress.Enabled = !busy && _firewallAddress.Items.Count > 1;
        _firewallTabs.Enabled = !busy;
        FirewallAddButton.Enabled = enabled;
        FirewallOpenButton.Enabled = enabled && CurrentRules().Any(r => r.Saved is null || r.Removing);
        foreach (var row in _firewallRows) row.SetBusy(!enabled);
        RenderFirewallFooter();
    }

    private void RenderFirewallFooter()
    {
        var rows = CurrentRules().ToArray();
        var added = rows.Count(r => r.Saved is null);
        var removed = rows.Count(r => r.Removing);
        _firewallCount.ForeColor = _firewallError is null ? UiTheme.Text : UiTheme.Red;
        _firewallCount.Text = _firewallError is not null ? UiText.Render(_firewallError)
            : _loadingFirewall ? UiText.Get("App.Firewall.Loading")
            : _firewallAddress.SelectedIndex < 0 ? UiText.Get("App.Firewall.NoAddress")
            : UiText.Get(added + removed == 0 ? "App.Firewall.Count" : "App.Firewall.After", rows.Length - removed);
        _firewallChanges.Text = _firewallError is not null || _loadingFirewall ? ""
            : added + removed > 0 ? UiText.Get("App.Firewall.Changes", added, removed)
            : _hasLegacyRules ? UiText.Get("App.Firewall.Legacy") : "";
    }

    private void FirewallError(Exception error)
    {
        _firewallError = BackendText.FromException(error);
        RenderFirewallFooter();
        AppendLog(_firewallCount.Text);
    }

    private async Task SaveFirewallChangesAsync(CancellationToken token)
    {
        try
        {
            var rows = CurrentRules().ToArray();
            var retained = rows.Where(r => r.Saved is not null && !r.Removing).Select(r => r.Saved!).ToList();
            var changes = rows.Where(r => r.Removing).Select(r => new FirewallChange(r.Saved!, true)).ToList();
            foreach (var row in rows.Where(r => r.Saved is null))
            {
                try
                {
                    var draft = row.Draft();
                    if (retained.Any(draft.Overlaps))
                        throw BackendText.TextException<ArgumentException>(BackendText.B("Firewall.Overlap", draft.Source));
                    retained.Add(draft);
                    changes.Add(new(draft, false));
                }
                catch (ArgumentException)
                {
                    _firewallRowsHost.ScrollControlIntoView(row);
                    throw;
                }
            }
            if (changes.Count == 0 || !Confirm(UiText.Get("App.Firewall.Confirm"), ReviewFirewall(changes), highRisk: true)) return;
            var snapshot = await _networkTools!.ApplyFirewallAsync(changes, token);
            if (IsDisposed || Disposing) return;
            ReloadRules(snapshot, all: false);
            AppendLog(UiText.Get("App.Firewall.SavedLog", changes.Count));
        }
        catch (Exception error) when (error is not OperationCanceledException) { FirewallError(error); }
    }

    private string ReviewFirewall(List<FirewallChange> changes)
    {
        var lines = new List<string> { UiText.Get("App.Firewall.Scope", _firewallAddress.Text), "" };
        foreach (var (rule, remove) in changes)
        {
            var ports = rule.IsOpc ? UiText.Get("App.Firewall.Dynamic") : rule.Ports!;
            lines.Add(UiText.Get(remove ? "App.Firewall.Remove" : "App.Firewall.New") +
                $"   {rule.Source}    {rule.Protocol.ToString().ToUpperInvariant()} {ports}");
            if (rule.AddressCount > 1)
                lines.Add(UiText.Get("App.Firewall.Addresses", rule.Source.Split('/', '-')[0], rule.LastAddress, rule.AddressCount));
            if (!rule.IsOpc && rule.PortCount > 1) lines.Add(UiText.Get("App.Firewall.PortCount", rule.PortCount));
        }
        lines.Add("");
        if (OpcRules && changes.Any(c => !c.Remove)) lines.Add(UiText.Get("App.Firewall.RpcScope"));
        lines.Add(UiText.Get("App.Firewall.Owned"));
        if (_hasLegacyRules) lines.Add(UiText.Get("App.Firewall.Legacy"));
        return string.Join(Environment.NewLine, lines);
    }
}
