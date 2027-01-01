using DComEasy.Core.Common;
using DComEasy.Core.Connections;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;
using DComEasy.Core.Network;

namespace DComEasy.App;

public partial class MainForm
{
    private readonly INetworkToolsService? _networkTools;
    private CancellationTokenSource? _parallelNetworkCheck;
    private TextBox NetworkHostTextBox = null!;
    private TextBox NetworkServerTextBox = null!;
    private TextBox NetworkPortTextBox = null!;
    private Button FirewallAddButton = null!;
    private readonly List<FirewallPortRow> _firewallRows = [];
    private Panel _firewallRowsHost = null!;
    private TableLayoutPanel _networkLayout = null!;
    private Button NetworkCheckButton = null!;
    private Button FirewallOpenButton = null!;
    private DataGridView NetworkGrid = null!;
    private readonly GuideLink _networkGuide = new("NetworkGuide");
    private TextBox _networkNotice = null!;
    private TextBox _networkNoticeDetail = null!;
    private TextBox _networkTiming = null!;
    private TableLayoutPanel _networkSummaryPanel = null!;
    private DateTime _networkCheckedAt;
    private TimeSpan _networkElapsed;
    private IReadOnlyList<InspectionItem> _networkItems = [];
    private LocalizedText _networkMessage = LocalizedText.Raw(string.Empty);

    private Control BuildNetworkPage()
    {
        _networkNotice = UiBindings.Bind(new TextBox
        {
            BackColor = UiTheme.Surface, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill,
            Font = UiTheme.BodyFont(strong: true), ForeColor = UiTheme.MutedText, ReadOnly = true,
            TabStop = false, Margin = Padding.Empty
        }, "Text", () => UiText.Render(_networkMessage));
        _networkNoticeDetail = new TextBox
        {
            BackColor = UiTheme.Surface, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill,
            Font = UiTheme.GridFont(), ForeColor = UiTheme.MutedText, ReadOnly = true,
            TabStop = false, Margin = Padding.Empty
        };
        _networkTiming = new TextBox
        {
            BackColor = UiTheme.Surface, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill,
            Font = UiTheme.GridFont(), ForeColor = UiTheme.MutedText, Multiline = true,
            ReadOnly = true, TabStop = false, TextAlign = HorizontalAlignment.Right, Margin = Padding.Empty
        };
        _networkSummaryPanel = new TableLayoutPanel
        {
            BackColor = UiTheme.Surface, ColumnCount = 3, Dock = DockStyle.Fill,
            Height = 56, Visible = false,
            Margin = new Padding(0, 0, SystemInformation.VerticalScrollBarWidth, 0),
            Padding = new Padding(16, 8, 16, 8), RowCount = 2
        };
        _networkSummaryPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _networkSummaryPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _networkSummaryPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        _networkSummaryPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        _networkSummaryPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        _networkSummaryPanel.Controls.Add(_networkNotice, 0, 0);
        _networkSummaryPanel.Controls.Add(_networkNoticeDetail, 0, 1);
        _networkSummaryPanel.Controls.Add(_networkGuide, 1, 0);
        _networkSummaryPanel.SetRowSpan(_networkGuide, 2);
        _networkSummaryPanel.Controls.Add(_networkTiming, 2, 0);
        _networkSummaryPanel.SetRowSpan(_networkTiming, 2);
        UiBindings.BindAction(_networkSummaryPanel, "SummaryDetails", RenderNetworkSummaryDetails);
        NetworkHostTextBox = InputTextBox();
        NetworkHostTextBox.Text = "localhost";
        NetworkServerTextBox = InputTextBox();
        NetworkServerTextBox.MaxLength = 255;
        UiBindings.Bind(NetworkServerTextBox, "PlaceholderText", () => UiText.Get("App.Network.ServerHint"));
        NetworkPortTextBox = InputTextBox();
        NetworkPortTextBox.Text = "135";
        NetworkPortTextBox.MaxLength = 5;
        NetworkCheckButton = ActionButton(() => UiText.Get("App.Network.Check"), primary: true);
        ((ThemedButton)NetworkCheckButton).Icon = ThemedButtonIcon.Play;
        NetworkCheckButton.Click += async (_, _) => await RunNetworkCheckAsync();
        var targetFields = ToolFieldRow(
            (NetworkInlineField("App.Network.Host", NetworkHostTextBox), 42, false),
            (NetworkInlineField("App.Network.OpcServer", NetworkServerTextBox), 58, false),
            (NetworkInlineField("App.Connection.Port", NetworkPortTextBox), 174, true));

        NetworkGrid = new TextSelectableDataGridView();
        UiTheme.StyleGrid(NetworkGrid, fullRowSelection: true);
        NetworkGrid.ReadOnly = true;
        NetworkGrid.DefaultCellStyle.Font = UiTheme.GridFont();
        NetworkGrid.ColumnHeadersDefaultCellStyle.Font = UiTheme.GridFont(strong: true);
        NetworkGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        NetworkGrid.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
        foreach (var (name, resource, width, weight) in new[]
                 { ("NetworkScope", "Scope", 90, 10F), ("NetworkItem", "Item", 110, 20F),
                   ("NetworkValue", "Value", 160, 30F), ("NetworkStatus", "Status", 76, 10F),
                   ("NetworkDetail", "Detail", 200, 40F) })
        {
            var column = new DataGridViewTextBoxColumn { Name = name, MinimumWidth = width, FillWeight = weight };
            UiBindings.Bind(column, "HeaderText", () => UiText.Get("App.Network." + resource));
            NetworkGrid.Columns.Add(column);
        }
        UiBindings.BindAction(NetworkGrid, "ScopeWidth", () =>
        {
            var text = UiText.Render(BackendText.B("Network.Target", "255.255.255.255"), "");
            NetworkGrid.Columns["NetworkScope"]!.MinimumWidth = TextRenderer.MeasureText(text,
                NetworkGrid.DefaultCellStyle.Font, Size.Empty, TextFormatFlags.SingleLine).Width
                + NetworkGrid.DefaultCellStyle.Padding.Horizontal + 12;
        });
        ConfigureNonSortableColumns(NetworkGrid);
        NetworkHostTextBox.Font = NetworkServerTextBox.Font = NetworkPortTextBox.Font = UiTheme.BodyFont();
        UiBindings.BindAction(NetworkGrid, "Results", RenderNetworkResults);
        var workspace = NetworkWorkspace(targetFields);
        SetNetworkBusy(false);
        return workspace;
    }

    private bool NetworkMatchesConnection() => NetworkHostTextBox.Text.Trim()
        .Equals(HostTextBox.Text.Trim(), StringComparison.OrdinalIgnoreCase);

    private void InitializeNetworkServer()
    {
        // Never carry a server or a CLSID to a different machine.
        void Fill()
        {
            NetworkServerTextBox.Text = !NetworkMatchesConnection() ? "" :
                ClsidTextBox.Text.Trim().Length > 0 ? ClsidTextBox.Text.Trim() : ProgIdTextBox.Text.Trim();
        }
        NetworkHostTextBox.TextChanged += (_, _) => Fill();
        void ConnectionChanged(object? sender, EventArgs e)
        {
            if (NetworkMatchesConnection() && !NetworkServerTextBox.ReadOnly) Fill();
        }
        HostTextBox.TextChanged += ConnectionChanged;
        ProgIdTextBox.TextChanged += ConnectionChanged;
        ClsidTextBox.TextChanged += ConnectionChanged;
        Fill();
    }

    private async Task RunNetworkCheckAsync()
    {
        if (_parallelNetworkCheck is { } active)
        {
            NetworkCheckButton.Enabled = false;
            await active.CancelAsync();
            return;
        }
        // A read-only network check must not replace the foreground operation's token or timer.
        using var check = new CancellationTokenSource();
        _parallelNetworkCheck = check;
        SetNetworkBusy(true);
        var work = InspectNetworkAsync(check.Token);
        try { await work.WaitAsync(check.Token); }
        catch (OperationCanceledException ex)
        {
            if (IsDisposed || Disposing) return;
            if (!check.IsCancellationRequested) NetworkError(ex);
            else
            {
                _networkItems = [];
                RenderNetworkResults();
                NetworkNotice(LocalizedText.Resource("App.Network.Cancelled"));
                _ = ObserveCancelledWorkAsync(work, false);
            }
        }
        finally
        {
            _parallelNetworkCheck = null;
            if (!IsDisposed && !Disposing) SetNetworkBusy(_isBusy);
        }
    }

    private async Task InspectNetworkAsync(CancellationToken token)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var port = ReadNetworkPort(NetworkPortTextBox);
            var host = new ConnectionProbeRequest(NetworkHostTextBox.Text, "Network", port: port).Host;
            var server = NetworkServerTextBox.Text.Trim();
            var sameHost = NetworkMatchesConnection();
            _networkItems = [];
            RenderNetworkResults();
            NetworkNotice(LocalizedText.Resource("App.Network.Checking"));
            var items = await Task.Run(() => _networkTools!.InspectAsync(host, port, token), token);
            token.ThrowIfCancellationRequested();
            var rpc = items.FirstOrDefault(item => item.NameText?.Key == "Backend.Network.Rpc");
            var summary = rpc?.ValueText;
            if (rpc is { ValueText.Key: "Backend.Network.RpcRemote", Status: InspectionStatus.Passed })
            {
                _networkItems = items;
                RenderNetworkResults();
                NetworkNotice(LocalizedText.Resource("App.Network.CheckOpc"));
                var ports = server.Length == 0 && !sameHost ? OpcPortDiagnostics.Unchecked(host, "SelectOpc")
                    : await _presenter.InspectOpcPortsAsync(host, server, token);
                token.ThrowIfCancellationRequested();
                items = [.. ports, .. items];
                var failure = items.FirstOrDefault(row => row.Status == InspectionStatus.Failed);
                summary = failure is not null
                    ? LocalizedText.Resource("App.Network.PortsFailed", failure.NameText ?? LocalizedText.Raw(failure.Name))
                    : LocalizedText.Resource(ports.All(row => row.Status == InspectionStatus.Passed)
                        ? "App.Network.PortsOK" : "App.Network.PortsPartial");
            }
            else if (rpc is { Status: not InspectionStatus.Passed } && server.Length > 0)
            {
                items = [.. items, .. OpcPortDiagnostics.Unchecked(host, "NeedRpc")];
            }
            _networkItems = items;
            stopwatch.Stop();
            _networkCheckedAt = DateTime.Now;
            _networkElapsed = stopwatch.Elapsed;
            RenderNetworkResults();
            NetworkNotice(summary is { } value
                ? LocalizedText.Resource("App.Network.RpcSummary", value, LocalizedText.Raw(host))
                : LocalizedText.Resource("App.Network.Checked", LocalizedText.Raw(host), BackendText.AsText(port)));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (!token.IsCancellationRequested) NetworkError(exception);
        }
    }

    private static int ReadNetworkPort(TextBox field) => int.TryParse(field.Text.Trim(), out var port) && port is >= 1 and <= 65535
        ? port : throw BackendText.TextException<ArgumentException>(BackendText.B("Probe.InvalidPort"));

    private void NetworkError(Exception exception)
    {
        NetworkNotice(BackendText.FromException(exception), true);
        AppendLog(UiText.Render(_networkMessage));
    }

    private bool NetworkCheckCompleted => _networkMessage.Key is "App.Network.Checked" or "App.Network.RpcSummary";

    private void NetworkNotice(LocalizedText text, bool error = false)
    {
        _networkMessage = text;
        _networkGuide.SetTopic(error ? GuideTopic.Network : null);
        _networkNotice.Text = UiText.Render(text);
        var completed = NetworkCheckCompleted;
        var failed = error || completed && _networkItems.Any(i => i.Status is InspectionStatus.Failed or InspectionStatus.ReadFailed);
        var warning = completed && _networkItems.Any(i => i.Status is InspectionStatus.Warning or InspectionStatus.Unverified);
        var background = failed ? UiTheme.RedSurface : warning ? UiTheme.AmberSurface
            : completed ? UiTheme.SuccessSurface : UiTheme.Surface;
        _networkNotice.ForeColor = failed ? UiTheme.Red : warning ? UiTheme.Amber
            : completed ? UiTheme.Success : UiTheme.MutedText;
        _networkSummaryPanel.BackColor = background;
        _networkNotice.BackColor = _networkNoticeDetail.BackColor = _networkTiming.BackColor = background;
        RenderNetworkSummaryDetails();
    }

    private void RenderNetworkSummaryDetails()
    {
        if (NetworkCheckCompleted)
        {
            var passed = _networkItems.Count(item => item.Status == InspectionStatus.Passed);
            var attention = _networkItems.Count(GuideTopics.NeedsHelp);
            var information = _networkItems.Count - passed - attention;
            _networkNoticeDetail.Text = information > 0
                ? UiText.Get("App.Network.CompletedWithInfo", _networkItems.Count, passed, information, attention)
                : UiText.Get("App.Network.CompletedDetail", _networkItems.Count, passed, attention);
            _networkTiming.Text = UiText.Get("App.Network.CheckedAt", _networkCheckedAt.ToString("yyyy-MM-dd HH:mm:ss"))
                + Environment.NewLine + UiText.Get("App.Network.ElapsedTime", _networkElapsed.TotalSeconds.ToString("F1"));
        }
        else
        {
            _networkNoticeDetail.Clear();
            _networkTiming.Clear();
        }
    }

    private void RenderNetworkResults()
    {
        NetworkGrid.Rows.Clear();
        foreach (var item in _networkItems)
        {
            var row = NetworkGrid.Rows[NetworkGrid.Rows.Add(
                UiText.Render(item.CategoryText, item.Category), UiText.Render(item.NameText, item.Name),
                UiText.Render(item.ValueText, item.Value),
                UiText.Get("App.Network." + item.Status), UiText.Render(item.DetailText, item.Detail))];
            row.Cells["NetworkStatus"].Style.ForeColor = item.Status switch
            { InspectionStatus.Failed => UiTheme.Red, InspectionStatus.Warning or InspectionStatus.Unverified => UiTheme.Amber,
              InspectionStatus.Passed => UiTheme.Success, InspectionStatus.Information => UiTheme.Accent,
              _ => UiTheme.MutedText };
            GuideTopics.Network(row.Cells["NetworkDetail"], item);
        }
    }

    private void SetNetworkBusy(bool busy)
    {
        var running = _parallelNetworkCheck is not null;
        var checking = running || busy && _activeProgress is null;
        NetworkCheckButton.Enabled = _networkTools is not null && (!checking || _parallelNetworkCheck is { IsCancellationRequested: false });
        ((ThemedButton)NetworkCheckButton).Icon = running ? ThemedButtonIcon.Stop : ThemedButtonIcon.Play;
        UiBindings.Bind(NetworkCheckButton, "Text", () => UiText.Get(
            _parallelNetworkCheck is null ? "App.Network.Check" : "App.Network.CancelCheck"));
        NetworkHostTextBox.ReadOnly = NetworkServerTextBox.ReadOnly = NetworkPortTextBox.ReadOnly = checking;
        busy |= running;
        SetFirewallBusy(busy);
    }
}
