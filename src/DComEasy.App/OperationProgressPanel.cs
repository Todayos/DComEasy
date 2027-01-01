using DComEasy.Core.Localization;

namespace DComEasy.App;

internal sealed class OperationProgressPanel : TableLayoutPanel
{
    private readonly Label _title;
    private readonly Label _elapsed;
    private readonly Label _detail;
    private readonly AppIconControl _clock;
    private readonly AppIconControl[] _markers;
    private readonly string[] _steps;
    private readonly Label[] _names;
    private readonly Label[] _states;
    private int _current;
    private int _failed = -1;
    private int _seconds;
    private bool _expired;
    private Func<string>? _stage;
    internal string CurrentStep => _steps[_current];

    internal OperationProgressPanel(bool configuration)
    {
        Name = configuration ? "ConfigurationProgress" : "ConnectionProgress";
        Visible = false;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        BackColor = UiTheme.Surface;
        AutoSize = configuration;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        ColumnCount = 3;
        ColumnStyles.Add(new(SizeType.Absolute, 30));
        ColumnStyles.Add(new(SizeType.Percent, 100));
        ColumnStyles.Add(new(SizeType.AutoSize));
        _steps = configuration ? ["Prepare", "Apply", "Verify"] : ["Credentials", "Connect", "Browse"];
        _names = new Label[_steps.Length];
        _states = new Label[_steps.Length];
        _markers = new AppIconControl[_steps.Length];
        _clock = Marker(0);
        _title = Cell(1, 0, true);
        _elapsed = Cell(2, 0, true);
        _elapsed.Name = "OperationElapsed";
        for (var i = 0; i < _steps.Length; i++)
        {
            _markers[i] = Marker(i + 1);
            _names[i] = Cell(1, i + 1);
            _states[i] = Cell(2, i + 1);
            if (!configuration) RowStyles[i + 1] = new RowStyle(SizeType.Percent, 1F);
        }
        _detail = Cell(0, _steps.Length + 1);
        SetColumnSpan(_detail, 3);
        UiBindings.BindAction(this, "Progress", Render);

        AppIconControl Marker(int row)
        {
            var marker = new AppIconControl(AppIcon.Clock, UiTheme.Accent, row == 0 ? 17 : 14)
            {
                Dock = DockStyle.Fill, TabStop = false
            };
            Controls.Add(marker, 0, row);
            return marker;
        }

        Label Cell(int column, int row, bool banner = false)
        {
            if (column != 2) RowStyles.Add(new(SizeType.AutoSize));
            var label = new Label
            {
                AutoSize = true, Dock = DockStyle.Fill, Font = UiTheme.BodyFont(strong: banner),
                Margin = Padding.Empty, Padding = new Padding(column == 1 ? 0 : 8, banner ? 10 : 6, 9, banner ? 10 : 6),
                TextAlign = column == 2 ? ContentAlignment.MiddleRight : ContentAlignment.MiddleLeft
            };
            Controls.Add(label, column, row);
            return label;
        }
    }

    internal void Start()
    {
        _current = 0;
        _failed = -1;
        _expired = false;
        _stage = null;
        _seconds = 0;
        Render();
        Visible = true;
        BringToFront();
    }

    internal void Advance(string step, bool previousFailed)
    {
        if (previousFailed) _failed = _current;
        _current = Array.IndexOf(_steps, step);
        Render();
    }

    internal void Detail(Func<string> stage, bool expired = false)
    {
        _expired = expired;
        _stage = stage;
        Render();
    }

    internal void Tick(TimeSpan elapsed)
    {
        _seconds = (int)elapsed.TotalSeconds;
        _elapsed.Text = UiText.Get("App.Network.ElapsedTime", _seconds);
    }

    private void Render()
    {
        SuspendLayout();
        _title.Text = UiText.Get("App.Progress." + (_expired ? "Timeout" :
            _steps[0] == "Prepare" ? "Configuring" : "Testing"));
        _title.BackColor = _elapsed.BackColor = _expired ? UiTheme.RedSurface : UiTheme.SurfaceRaised;
        _title.ForeColor = _elapsed.ForeColor = _expired ? UiTheme.Red : UiTheme.Accent;
        _clock.Icon = _expired ? AppIcon.Error : AppIcon.Clock;
        _clock.BackColor = _title.BackColor;
        _clock.ForeColor = _title.ForeColor;
        _elapsed.Text = UiText.Get("App.Network.ElapsedTime", _seconds);
        for (var i = 0; i < _steps.Length; i++)
        {
            var status = i < _current ? "Done" : i > _current ? (_expired ? "Skipped" : "Waiting")
                : _expired ? "Timeout" : "Running";
            _names[i].Text = UiText.Get("App.Progress." + _steps[i]);
            _names[i].ForeColor = i == _current ? _title.ForeColor : i < _current ? UiTheme.Text : UiTheme.MutedText;
            _states[i].Text = UiText.Get(i == _failed ? "App.MainForm_Workflow.Failed" : "App.Progress." + status);
            _states[i].ForeColor = i == _failed ? UiTheme.Red : i < _current ? UiTheme.Success : _names[i].ForeColor;
            _markers[i].Icon = i == _failed ? AppIcon.Error : i < _current ? AppIcon.Check : i > _current ? AppIcon.Unset :
                _expired ? AppIcon.Error : AppIcon.Refresh;
            _markers[i].ForeColor = _states[i].ForeColor;
        }
        _detail.ForeColor = _expired ? UiTheme.Red : UiTheme.MutedText;
        _detail.Text = _stage?.Invoke() ?? "";
        _detail.Visible = _detail.Text.Length > 0 && _detail.Text != _names[_current].Text;
        ResumeLayout(true);
    }
}
