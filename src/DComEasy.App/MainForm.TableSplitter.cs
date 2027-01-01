using DComEasy.Core.Localization;

namespace DComEasy.App;

public partial class MainForm
{
    private sealed class TableStack : TableLayoutPanel
    {
        // Composite both panes and their child windows before showing a resized frame.
        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ExStyle |= 0x02000000; // WS_EX_COMPOSITED
                return parameters;
            }
        }
    }

    // StackTables works in logical pixels. Grid row heights and margins are already scaled.
    private static int GridSectionHeight(DataGridView grid, int padding)
    {
        var rows = grid.RowCount == 0 ? grid.RowTemplate.Height
            : grid.Rows.GetRowsHeight(DataGridViewElementStates.Visible);
        var horizontal = grid.ScrollBars == ScrollBars.Horizontal &&
            grid.Columns.Cast<DataGridViewColumn>().Where(c => c.Visible).Sum(c => c.MinimumWidth) > grid.ClientSize.Width
            ? SystemInformation.HorizontalScrollBarHeight : 0;
        return padding + (int)Math.Ceiling((grid.Margin.Vertical + grid.ColumnHeadersHeight + rows + horizontal) * 96f / grid.DeviceDpi);
    }

    private Control StackTables(string name, Control upper, Control lower, int minUpper, int minLower,
        Func<int, int> defaultHeight, int gap = 16, DataGridView? content = null)
    {
        var stack = new TableStack
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = UiTheme.Window,
            ColumnCount = 1, RowCount = 3, AutoScroll = true
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var upperRow = new RowStyle(SizeType.Absolute, minUpper);
        stack.RowStyles.Add(upperRow);
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, gap));
        stack.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var grip = new Control
        {
            Name = name, Dock = DockStyle.Fill, Margin = Padding.Empty, Cursor = Cursors.HSplit,
            AccessibleRole = AccessibleRole.Separator, TabStop = true
        };
        var tip = new ThemedToolTip(components!);
        UiBindings.BindAction(grip, "ResizeHint", () =>
        {
            grip.AccessibleName = UiText.Get("App.Grid.ResizeHint");
            tip.SetToolTip(grip, grip.AccessibleName);
        });
        stack.Controls.Add(upper, 0, 0);
        stack.Controls.Add(grip, 0, 1);
        stack.Controls.Add(lower, 0, 2);

        // Keep each page's choice in logical pixels. A smaller window only clamps the visible height.
        float? preferred = null;
        int TargetHeight(int? requested)
        {
            var scale = stack.DeviceDpi / 96f;
            var minimum = stack.LogicalToDeviceUnits(minUpper);
            var bottom = stack.LogicalToDeviceUnits(minLower);
            var available = Math.Max(minimum + bottom, stack.ClientSize.Height - stack.LogicalToDeviceUnits(gap));
            var initial = preferred ?? defaultHeight((int)Math.Round(available / scale));
            return Math.Clamp(requested ?? (int)Math.Round(initial * scale), minimum, available - bottom);
        }
        void Fit(int? requested = null)
        {
            var height = TargetHeight(requested);
            if (requested.HasValue && height != TargetHeight(null)) preferred = height * 96f / stack.DeviceDpi;
            if (upperRow.Height != height) upperRow.Height = height;
        }
        void ScaleRows()
        {
            var separator = stack.LogicalToDeviceUnits(gap);
            stack.AutoScrollMinSize = new Size(0,
                stack.LogicalToDeviceUnits(minUpper) + stack.LogicalToDeviceUnits(minLower) + separator);
            stack.RowStyles[1].Height = separator;
            Fit();
        }
        stack.SizeChanged += (_, _) => Fit();
        if (content is not null)
        {
            content.RowsAdded += (_, _) => Fit();
            content.RowsRemoved += (_, _) => Fit();
            if (content.ScrollBars == ScrollBars.Horizontal)
            {
                var width = content.ClientSize.Width;
                content.SizeChanged += (_, _) =>
                {
                    if (width == content.ClientSize.Width) return;
                    width = content.ClientSize.Width;
                    Fit();
                };
            }
        }
        stack.DpiChangedAfterParent += (_, _) => ScaleRows();
        ScaleRows();

        var hovered = false;
        grip.Paint += (_, e) =>
        {
            var active = hovered || grip.Capture || grip.Focused;
            using var pen = new Pen(active ? UiTheme.Accent : UiTheme.BorderStrong, grip.LogicalToDeviceUnits(3))
            {
                StartCap = System.Drawing.Drawing2D.LineCap.Round,
                EndCap = System.Drawing.Drawing2D.LineCap.Round
            };
            var center = new Point(grip.Width / 2, grip.Height / 2);
            var half = grip.LogicalToDeviceUnits(24);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.DrawLine(pen, center.X - half, center.Y, center.X + half, center.Y);
        };
        grip.SizeChanged += (_, _) => grip.Invalidate();
        grip.MouseEnter += (_, _) => { hovered = true; grip.Invalidate(); };
        grip.MouseLeave += (_, _) => { hovered = false; grip.Invalidate(); };
        grip.GotFocus += (_, _) => grip.Invalidate();
        grip.LostFocus += (_, _) => grip.Invalidate();

        // Keep the initial screen offset fixed even as the grip moves under the pointer.
        int? offset = null;
        int? pending = null;
        void ResizePanes()
        {
            if (pending is not int height) return;
            pending = null;
            if (upperRow.Height != height) upperRow.Height = height;
        }
        grip.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks == 2) { preferred = null; Fit(); return; }
            offset = grip.PointToScreen(e.Location).Y - (int)upperRow.Height;
            tip.Active = false;
            grip.Capture = true;
        };
        grip.MouseMove += (_, e) =>
        {
            if (offset is not int start) return;
            // Coalesce queued moves and resize both panes for the latest screen position.
            var height = TargetHeight(grip.PointToScreen(e.Location).Y - start);
            if (pending is null && upperRow.Height == height) return;
            if (!pending.HasValue) grip.BeginInvoke(ResizePanes);
            pending = height;
        };
        grip.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || offset is not int start) return;
            Fit(grip.PointToScreen(e.Location).Y - start);
            grip.Capture = false;
        };
        grip.MouseCaptureChanged += (_, _) =>
        {
            if (!grip.Capture && offset.HasValue)
            {
                pending = null;
                offset = null;
                tip.Active = true;
                // A cancelled drag restores the original preference. MouseUp commits the new one.
                Fit();
            }
            grip.Invalidate();
        };
        grip.PreviewKeyDown += (_, e) =>
            e.IsInputKey = e.KeyCode is Keys.Up or Keys.Down || (offset.HasValue && e.KeyCode == Keys.Escape);
        grip.KeyDown += (_, e) =>
        {
            if (offset.HasValue)
            {
                if (e.KeyCode == Keys.Escape) { grip.Capture = false; e.Handled = true; }
                return;
            }
            if (e.KeyCode is not (Keys.Up or Keys.Down)) return;
            Fit((int)upperRow.Height + grip.LogicalToDeviceUnits(8) * (e.KeyCode == Keys.Up ? -1 : 1));
            e.Handled = true;
        };
        return stack;
    }
}
