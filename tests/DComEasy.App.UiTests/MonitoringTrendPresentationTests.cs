using DComEasy.App;
using DComEasy.App.Monitoring;
using DComEasy.Core.Monitoring;

internal static partial class Program
{
    private static void CheckMonitoringTrendPresentation()
    {
        var snapshot = MonitoringReportSnapshot();
        var draft = MonitoringTaskDraft.FromDefinition(Definition(snapshot.TaskId, "trend presentation")) with { Points = snapshot.Points };
        var longError = "read, failed\nfull detail\n" + new string('x', 500);
        IReadOnlyList<MonitoringBatch> batches = snapshot.Batches.Select(batch => batch with
        {
            Samples = batch.Samples.Select(sample => sample.Error is null ? sample : sample with { Error = longError }).ToArray()
        }).ToArray();
        var reads = 0;
        Func<Guid, Task<IReadOnlyList<MonitoringBatch>>> read = _ =>
        { reads++; return Task.FromResult(batches); };
        var type = typeof(MonitoringPage).Assembly.GetType("DComEasy.App.Monitoring.MonitoringTrendWindow")!;
        using var window = (Form)Activator.CreateInstance(type, PrivateInstance, null, [draft, read, batches, null], null)!;
        window.Show(); Application.DoEvents();
        Field<System.Windows.Forms.Timer>(window, "_timer").Stop();
        var grid = Field<DataGridView>(window, "_samples");
        var tabs = Descendants(window).OfType<TabControl>().Single();
        tabs.SelectedIndex = 1;
        Application.DoEvents();
        string Timestamp(MonitoringBatch batch) => batch.SampledAtUtc.ToLocalTime()
            .ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
        Check(grid.RowCount == 3 && grid.ColumnCount == 3 && grid.Columns[0].Frozen && !grid.Columns[1].Frozen
              && grid.Columns[0].HeaderText == "时间" && grid.Columns[1].HeaderText == "Point, \"A\" (A)"
              && grid.Columns[2].HeaderText == "Point B (B)",
            "samples must freeze the timestamp and show each point in its own column with its ItemID");
        Check(Convert.ToString(grid[0, 0].Value) == Timestamp(batches[0])
              && Convert.ToString(grid[0, 2].Value) == Timestamp(batches[^1])
              && Convert.ToString(grid[1, 2].Value) == "1.25",
            "each client round must occupy a row ordered from oldest to newest");
        var expectedDataTime = new DateTimeOffset(2026, 10, 10, 2, 0, 1, 995, TimeSpan.Zero)
            .ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
        Check(grid[1, 2].ToolTipText.Contains(expectedDataTime) && grid[1, 2].ToolTipText.Contains("0x00C0"),
            "the sample tooltip must preserve the local OPC timestamp with milliseconds and quality");
        var failed = grid[2, 1];
        Check(grid.ContextMenuStrip is not null && grid.ShowCellToolTips && failed.ToolTipText.Contains(longError)
              && failed.ToolTipText.Contains("OPC") && failed.ToolTipText.Contains("—"),
            "a failed cell must expose the full error and distinguish an absent OPC timestamp");
        grid.CurrentCell = failed;
        grid.ClearSelection();
        for (var row = 0; row < 3; row++)
        for (var col = 1; col < 3; col++) grid[col, row].Selected = true;
        var include = (CheckBox)window.Controls.Find("IncludeSampleHeaders", true).Single();
        string Selection() => grid.GetClipboardContent()?.GetText(TextDataFormat.UnicodeText) ?? "";
        Check(Field<Label>(grid, "_selection").Text.Contains("已选 2 个点位 × 3 个时刻"),
            "selection counts must use point columns and time rows");
        var withHeaders = Selection().Split("\r\n");
        Check(withHeaders.Length == 4 && withHeaders[0] == "时间\tPoint, \"A\" (A)\tPoint B (B)"
              && withHeaders[1] == Timestamp(batches[0]) + "\t1.25\t10"
              && withHeaders[2] == Timestamp(batches[1]) + "\t0.8\t",
            "copy must include the timestamp per row and leave failed values blank");
        include.Checked = false;
        Check(Selection() == "1.25\t10\r\n0.8\t\r\n1.25\t12", "values-only TSV must preserve rectangular selection");
        string Csv() => (string)grid.GetType().GetMethod("BuildCsv", PrivateInstance)!.Invoke(grid, null)!;
        Check(Csv() == "时间,\"Point, \"\"A\"\" (A)\",Point B (B)\r\n"
              + Timestamp(batches[0]) + ",1.25,10\r\n" + Timestamp(batches[1]) + ",0.8,\r\n"
              + Timestamp(batches[2]) + ",1.25,12\r\n",
            "CSV must retain time rows and point columns, quote point names and leave errors empty");
        var search = (TextBox)window.Controls.Find("SampleSearch", true).Single();
        search.Text = "Point B";
        Check(grid.RowCount == 3 && grid.ColumnCount == 2 && grid.Columns[1].HeaderText == "Point B (B)"
              && Csv().StartsWith("时间,Point B (B)\r\n" + Timestamp(batches[0]) + ",10\r\n"),
            "search must filter point columns in both the table and CSV");
        search.Text = "unknown";
        Check(grid.RowCount == 0 && grid.ColumnCount == 1 && !window.Controls.Find("ExportSamples", true).Single().Enabled,
            "no matches must not produce empty timestamp rows");
        search.Clear();
        foreach (var size in new[] { new Size(720, 480), new Size(1150, 780) })
        {
            window.Size = size; Application.DoEvents();
            Check(grid.DisplayedColumnCount(false) >= 3 && grid.DisplayedRowCount(true) > 0,
                $"sample matrix must show identity and data at {size.Width}px");
        }
        tabs.SelectedIndex = 0;
        var timeWindow = window.GetType().GetField("_timeWindow", PrivateInstance)?.GetValue(window) as ComboBox;
        Check(timeWindow is not null, "trend page must provide a visible-time selector");
        if (timeWindow is not null)
        {
            Check(timeWindow.GetType().Name == "ThemedComboBox" && timeWindow.Items.Count == 5
                  && timeWindow.SelectedIndex == 0,
                "trend page must offer a themed one-to-five-minute range selector defaulting to one minute");
            var filter = Field<ComboBox>(window, "_points");
            var live = Field<MonitoringTrendControl>(window, "_chart");
            var firstColor = live.Series[1].Color;
            filter.SelectedIndex = 2;
            Check(live.Series.Count == 1 && live.Series[0].ItemId == "B" && live.Series[0].Color == firstColor,
                "choosing one point must isolate its curve without reassigning its color");
            filter.SelectedIndex = 0;
            Check(live.Series.Count == 2, "the all-points filter restores both curves");
            var readsBeforeRangeChange = reads;
            timeWindow.SelectedIndex = 4;
            Application.DoEvents();
            var chartAfterRangeChange = Field<MonitoringTrendControl>(window, "_chart");
            Check(reads == readsBeforeRangeChange
                  && chartAfterRangeChange.GetType().GetProperty("VisibleWindow")?.GetValue(chartAfterRangeChange)
                      is TimeSpan { TotalMinutes: 5 },
                "changing the displayed range must take effect immediately without starting another read");
        }
        var originalLanguage = DComEasy.Core.Localization.UiText.Culture.Name;
        try
        {
            foreach (var (culture, trendTitle, sampleTitle) in new[]
                     { ("zh-CN", "实时趋势", "采样明细"), ("en-US", "Live Trends", "Samples") })
            {
                DComEasy.Core.Localization.UiText.Select(culture);
                Check(tabs.TabPages[0].Text == trendTitle && tabs.TabPages[1].Text == sampleTitle,
                    $"{culture}: trend tabs must have concise captions without parenthesized explanations");
                Check(window.Text == draft.Name + " - " + (culture == "zh-CN" ? "全部点位趋势" : "All-point trends"),
                    $"{culture}: trend window title must follow the selected interface language");
                var timeHeader = culture == "zh-CN" ? "时间" : "Time";
                include.Checked = true;
                grid.SelectAll();
                Check(grid.Columns[0].HeaderText == timeHeader && Csv().StartsWith(timeHeader + ",")
                      && Selection().StartsWith(timeHeader + "\t"),
                    $"{culture}: sample grid, CSV and clipboard must use the same short time header");
                include.Checked = false;
                using var bold = new Font(tabs.Font, FontStyle.Bold);
                for (var index = 0; index < tabs.TabCount; index++)
                {
                    var title = tabs.TabPages[index].Text;
                    var textWidth = TextRenderer.MeasureText(title, bold, new Size(1000, tabs.Height),
                        TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;
                    Check(tabs.GetTabRect(index).Width >= textWidth + 32,
                        $"{culture}: tab '{title}' must fit its full caption without an ellipsis");
                }
            }
        }
        finally { DComEasy.Core.Localization.UiText.Select(originalLanguage); }
        var styles = ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer;
        Check((bool)typeof(Control).GetMethod("GetStyle", PrivateInstance)!.Invoke(tabs, [styles])!,
            "live trend tabs must render hover frames in one buffered paint instead of native background erasure");
        using var baseline = TabStrip();
        for (var index = 0; index < tabs.TabCount; index++)
        {
            var target = tabs.GetTabRect(index);
            var point = new Point(target.Left + target.Width / 2, target.Top + target.Height / 2);
            MonitoringSendMessage(tabs.Handle, 0x0200, IntPtr.Zero, new IntPtr((point.Y << 16) | point.X));
            Application.DoEvents();
            using var hovered = TabStrip();
            Check(Enumerable.Range(0, baseline.Width).All(x => Enumerable.Range(0, baseline.Height)
                    .All(y => baseline.GetPixel(x, y) == hovered.GetPixel(x, y))),
                "hovering either tab must not switch its painted frame to the native hot-track appearance");
        }

        var pause = Field<Control>(window, "_pause");
        Check(pause is Button && pause.Text.Contains("暂停") && pause.AccessibleName?.Contains("暂停") == true,
            "view refresh must use an accessible labeled action");
        if (pause is Button button)
        {
            var status = Field<TextBox>(window, "_status");
            foreach (var size in new[] { new Size(720, 480), new Size(1150, 780) })
            {
                window.Size = size; Application.DoEvents();
                var title = pause.Parent!.Controls.Find("SectionTitleLabel", false).Single();
                Check(pause.Parent.ClientSize.Width - pause.Right == (int)Math.Round(16f * pause.DeviceDpi / 96f)
                      && pause.Top < pause.Parent.Padding.Top && pause.Bottom <= pause.Parent.Padding.Top
                      && title.Right < pause.Left,
                    "pause icon must fit the section title row with a 16px scaled right inset at every window size");
                var scale = pause.DeviceDpi / 96f;
                Check(pause.Width >= (int)Math.Round(40 * scale) && pause.Height == (int)Math.Round(40 * scale),
                    "pause and resume must provide a 40px scaled click target without overlapping the tab strip");
                var sectionBounds = pause.Parent.RectangleToScreen(pause.Parent.ClientRectangle);
                var statusBounds = status.RectangleToScreen(status.ClientRectangle);
                var tabBounds = tabs.RectangleToScreen(tabs.ClientRectangle);
                Check(sectionBounds.Contains(statusBounds) && statusBounds.Left == tabBounds.Left
                      && statusBounds.Top - tabBounds.Bottom >= (int)Math.Round(8 * scale)
                      && sectionBounds.Bottom - statusBounds.Bottom >= (int)Math.Round(8 * scale),
                    "sample status must sit inside the trend card, aligned with the tab content and separated by padding");
                Check(status.Parent!.ClientRectangle.Contains(status.Bounds),
                    "the status field must remain fully visible when resizing the trend window");
            }
            CheckRefreshActionContrast();
            var chart = Field<MonitoringTrendControl>(window, "_chart");
            var beforePause = chart.RangeEndUtc;
            button.PerformClick();
            Check(button.AccessibleName?.Contains("继续") == true, "paused view must offer a resume action");
            CheckRefreshActionContrast();
            batches = [batches[^1] with { SampledAtUtc = beforePause.AddSeconds(1), RoundId = 4 }];
            var beforeReads = reads;
            ((Task)type.GetMethod("RefreshAsync", PrivateInstance)!.Invoke(window, null)!).GetAwaiter().GetResult();
            Check(reads == beforeReads + 1 && chart.RangeEndUtc == beforePause,
                "pause must freeze rendering while acquisition source synchronization continues");
            button.PerformClick(); Application.DoEvents();
            Check(chart.RangeEndUtc == beforePause.AddSeconds(1) && button.AccessibleName?.Contains("暂停") == true,
                "resume must immediately render the latest samples and restore the pause action");
            status.Text = "OPC connection failed.\r\nCode: 1722\r\nComplete transport details.";
            status.SelectAll();
            Check(status.Multiline && status.ScrollBars == ScrollBars.Vertical && status.ContextMenuStrip is not null
                  && status.SelectedText == "OPC connection failed.\r\nCode: 1722\r\nComplete transport details.",
                "the inset status field must retain complete selectable and scrollable error details");

            void CheckRefreshActionContrast()
            {
                var theme = typeof(MonitoringPage).Assembly.GetType("DComEasy.App.UiTheme")!;
                var accent = (Color)theme.GetField("Accent", System.Reflection.BindingFlags.Static | PrivateInstance)!.GetValue(null)!;
                var foreground = (Color)theme.GetField("PrimaryButtonText", System.Reflection.BindingFlags.Static | PrivateInstance)!.GetValue(null)!;
                Check((Color)button.GetType().GetProperty("EffectiveBackgroundColor", PrivateInstance)!.GetValue(button)! == accent
                      && (Color)button.GetType().GetProperty("EffectiveForegroundColor", PrivateInstance)!.GetValue(button)! == foreground,
                    "both pause and resume must use the high-contrast system primary action colors");
                using var frame = new Bitmap(button.Width, button.Height);
                button.DrawToBitmap(frame, new Rectangle(Point.Empty, frame.Size));
                var inset = frame.Height / 4; // Exclude rounded corners and the keyboard focus border.
                var glyphRows = Enumerable.Range(inset, frame.Height - inset * 2).Count(y =>
                    Enumerable.Range(inset, frame.Height - inset * 2).Any(x => frame.GetPixel(x, y).ToArgb() == foreground.ToArgb()));
                // The 22px play triangle has 11 fully white rows at 96 DPI;
                // its anti-aliased tips are not counted. The old 16px glyph has at most 9.
                Check(glyphRows >= (int)Math.Round(11 * button.DeviceDpi / 96f),
                    $"the pause/resume glyph must be visibly larger than the previous 16px glyph (solid rows: {glyphRows})");
            }
        }
        tabs.SelectedIndex = 1;
        var refresh = type.GetMethod("SetData", PrivateInstance)!;
        var midnight = new DateTimeOffset(2026, 10, 11, 0, 0, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 10, 11)));
        var original = snapshot.Batches[0];
        var split = new[] { -1000, 50, 250 }.Select((offset, n) => original with
        {
            RoundId = n + 1, SampledAtUtc = midnight.AddMilliseconds(offset),
            Samples = [original.Samples[0] with { DisplayValue = "0", NumericValue = 0 },
                original.Samples[1] with { Quality = 0 }]
        }).ToArray();
        refresh.Invoke(window, [draft, split]);
        var date = Field<ComboBox>(grid, "_date");
        Check(date.Items.Count == 2 && grid.RowCount == 2 && grid.ColumnCount == 3
              && Convert.ToString(grid[0, 0].Value) == Timestamp(split[1])
              && Convert.ToString(grid[0, 1].Value) == Timestamp(split[2]),
            "default to the latest local date and disambiguate same-second times");
        grid.SelectAll();
        Check(Selection() == Timestamp(split[1]) + "\t0\t\r\n" + Timestamp(split[2]) + "\t0\t"
              && grid[2, 1].Value is null && grid[2, 1].ToolTipText.Contains("质量无效"),
            "real zeroes survive copying and bad quality stays distinct from a zero");
        date.SelectedIndex = 0;
        Check(grid.RowCount == 1 && Convert.ToString(grid[0, 0].Value) == Timestamp(split[0]),
            "selecting the previous day must keep only that day's rows");
        var single = draft with { Points = [draft.Points[0]] };
        var full = Enumerable.Range(0, 1001).Select(n => original with
        {
            SampledAtUtc = midnight.AddSeconds(n), RoundId = n, Samples = [original.Samples[0]]
        }).ToArray();
        refresh.Invoke(window, [single, full]);
        Application.DoEvents();
        Check(grid.ColumnCount == 2 && grid.RowCount == 1000 && Convert.ToString(grid[0, 0].Value) == Timestamp(full[1])
              && Convert.ToString(grid[0, 999].Value) == Timestamp(full[^1]) && grid.Rows[999].Displayed,
            "one point must use just one value column and follow the latest of 1,000 time rows");
        tabs.SelectedIndex = 0;
        var located = (bool)grid.GetType().GetMethod("Locate", PrivateInstance)!.Invoke(grid, [full[12]])!;
        tabs.SelectedIndex = 1;
        Application.DoEvents();
        Check(located && grid.CurrentCell?.RowIndex == 11 && grid.Rows[11].Displayed
              && grid.SelectedCells.Count == 2 && grid[0, 11].Selected && grid[1, 11].Selected,
            "viewing a round from the chart must reveal and select that time row, not the latest one");

        var sameName = draft with { Points = [new("Value", "Device.A"), new("Value", "Device.B")] };
        var left = original.Samples[0] with { ItemId = "Device.A" };
        var right = original.Samples[1] with { ItemId = "Device.B" };
        refresh.Invoke(window, [sameName, new[] { original with { Samples = [right, left] },
            original with { RoundId = 2, SampledAtUtc = original.SampledAtUtc.AddSeconds(1), Samples = [right] } }]);
        Check(grid.Columns[1].HeaderText == "Value (Device.A)" && grid.Columns[2].HeaderText == "Value (Device.B)"
              && Convert.ToString(grid[1, 0].Value) == "1.25" && grid[1, 1].Value is null
              && Convert.ToString(grid[2, 1].Value) == "10",
            "duplicate names, reordered and missing samples must still align by ItemID");
        search.Text = "device.b";
        Check(grid.ColumnCount == 2 && grid.RowCount == 2 && grid.Columns[1].HeaderText == "Value (Device.B)"
              && Convert.ToString(grid[1, 1].Value) == "10",
            "filtering by ItemID must keep the matching point and all its time rows");
        window.Close(); Application.DoEvents();

        Bitmap TabStrip()
        {
            using var frame = new Bitmap(tabs.Width, tabs.Height);
            tabs.DrawToBitmap(frame, new Rectangle(Point.Empty, frame.Size));
            return frame.Clone(new Rectangle(0, 0, frame.Width, tabs.GetTabRect(0).Bottom), frame.PixelFormat);
        }
    }
}
