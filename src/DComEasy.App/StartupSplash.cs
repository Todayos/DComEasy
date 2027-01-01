using System.Drawing.Drawing2D;
using DComEasy.Core.Localization;

namespace DComEasy.App;

internal sealed class StartupSplash : RoundedDialog
{
    private readonly Label _stage;
    private readonly Label _percentage;
    private readonly StartupActivity _activity;
    private readonly StartupProgressTrack _track;
    private readonly System.Windows.Forms.Timer _animation = new() { Interval = 40 };
    private readonly Image _logo;
    private readonly Icon _icon;
    private int _progress;

    internal StartupSplash()
    {
        Name = "StartupSplash";
        Text = UiText.Get("App.Startup.Title");
        Font = UiTheme.BodyFont();
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        ClientSize = new Size(500 + Padding.Horizontal, DialogHeader.BarHeight + 186 + Padding.Vertical);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = UiTheme.Surface;
        ForeColor = UiTheme.Text;
        DoubleBuffered = true;
        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("DComEasy.App.AppIcon.ico")!;
        using var source = new Icon(stream, 64, 64);
        _icon = (Icon)source.Clone();
        Icon = _icon;
        _logo = source.ToBitmap();

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, DialogHeader.BarHeight));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(new DialogHeader(UiText.Get("App.Startup.Title"), AppIcon.Play), 0, 0);
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(28, 20, 28, 20),
            ColumnCount = 1, RowCount = 3, Margin = Padding.Empty
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));
        var brand = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        brand.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));
        brand.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        brand.Controls.Add(new PictureBox { Image = _logo, SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(64, 64), Margin = Padding.Empty }, 0, 0);
        var names = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, Margin = Padding.Empty };
        names.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        names.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        names.Controls.Add(new Label { Text = "DComEasy", Font = UiTheme.BrandTitleFont(), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = Padding.Empty }, 0, 0);
        names.Controls.Add(new Label { Text = "OPC DA  /  DCOM", ForeColor = UiTheme.MutedText, Dock = DockStyle.Fill, Margin = Padding.Empty }, 0, 1);
        brand.Controls.Add(names, 1, 0);
        body.Controls.Add(brand, 0, 0);

        var status = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        status.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 28));
        status.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        status.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84));
        _activity = new StartupActivity { Size = new Size(18, 18), Anchor = AnchorStyles.Left, Margin = Padding.Empty };
        _stage = new Label { Name = "StartupStage", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.MutedText, Margin = Padding.Empty };
        _percentage = new Label { Name = "StartupPercentage", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight, Font = UiTheme.BrandTitleFont(), Margin = Padding.Empty };
        status.Controls.Add(_activity, 0, 0);
        status.Controls.Add(_stage, 1, 0);
        status.Controls.Add(_percentage, 2, 0);
        body.Controls.Add(status, 0, 1);
        _track = new StartupProgressTrack { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2) };
        body.Controls.Add(_track, 0, 2);
        layout.Controls.Add(body, 0, 1);
        Controls.Add(layout);
        SetProgress(0, UiText.Get("App.Startup.Initializing"));
        _animation.Tick += (_, _) =>
        {
            _activity.Angle = (_activity.Angle + 12) % 360;
            _activity.Invalidate();
        };
        VisibleChanged += (_, _) => _animation.Enabled = Visible;
    }

    internal void SetProgress(int percentage, string stage)
    {
        if (IsDisposed || Disposing) return;
        // Animation never modifies this value; only completed work can advance it.
        _progress = Math.Max(_progress, Math.Clamp(percentage, 0, 100));
        _percentage.Text = $"{_progress}%";
        _stage.Text = stage;
        _track.Value = _progress;
        _track.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _animation.Dispose();
            _logo.Dispose();
            _icon.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class StartupActivity : Control
    {
        internal float Angle;
        internal StartupActivity() => DoubleBuffered = true;
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var bounds = new RectangleF(2, 2, Width - 4, Height - 4);
            using var track = new Pen(UiTheme.BorderStrong, 2);
            using var arc = new Pen(UiTheme.Text, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            e.Graphics.DrawEllipse(track, bounds);
            e.Graphics.DrawArc(arc, bounds, Angle, 100);
        }
    }

    private sealed class StartupProgressTrack : Control
    {
        internal int Value;
        internal StartupProgressTrack() => DoubleBuffered = true;
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = ThemedButton.CreateRoundedPath(new RectangleF(0, 0, Width, Height), Math.Max(1, Height / 2));
            using var track = new SolidBrush(UiTheme.SurfaceRaised);
            using var fill = new SolidBrush(UiTheme.Accent);
            e.Graphics.FillPath(track, path);
            var state = e.Graphics.Save();
            e.Graphics.SetClip(path);
            e.Graphics.FillRectangle(fill, 0, 0, Width * Value / 100F, Height);
            e.Graphics.Restore(state);
        }
    }
}
