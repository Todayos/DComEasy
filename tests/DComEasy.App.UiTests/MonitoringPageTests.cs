using DComEasy.App.Monitoring;
using DComEasy.App;
using DComEasy.Core.Connections;
using DComEasy.Core.Monitoring;

internal static partial class Program
{
    private static void CheckMonitoringUi()
    {
        var ui = typeof(MonitoringPage).Assembly.GetType("DComEasy.App.Monitoring.MonitoringUi")!;
        var formatError = ui.GetMethod("ErrorMessage", PrivateInstance | System.Reflection.BindingFlags.Static);
        Check(formatError is not null, "monitoring failures must format a user-facing reason without exception stack traces");
        if (formatError is not null)
        {
            try { throw new InvalidOperationException("RPC endpoint is unavailable. Code: 1722"); }
            catch (Exception exception)
            {
                var message = (string)formatError.Invoke(null, [exception])!;
                Check(message == "RPC endpoint is unavailable. Code: 1722", "connection error display must retain the complete reason/code without the exception type or stack");
            }
        }
        CheckMonitoringPointSelection();
        DComEasy.Core.Localization.UiText.Select("zh-CN");
        CheckMonitoringTrendPresentation();
        CheckMonitoringTrendPreviewUi();
        CheckMonitoringMultiTaskAdd();
        DComEasy.Core.Localization.UiText.Select("zh-CN");
        var snapshot = MonitoringReportSnapshot();
        var withoutRule = MonitoringTaskDraft.FromDefinition(new MonitoringTaskDefinition(snapshot.TaskId, snapshot.TaskName, snapshot.Server,
            snapshot.Points, 1, null, 60, 60, snapshot.OutputDirectory, "opc", snapshot.DetectionStartedAtUtc));
        var state = new MonitoringRunState(snapshot.TaskId, null, MonitoringCollectionState.Collecting,
            MonitoringDetectionState.NotStarted, null, snapshot.ActualEndUtc, null, null)
        { TaskStartedAtUtc = snapshot.DetectionStartedAtUtc };
        using var page = new MonitoringPage([withoutRule], [state]);
        Check(page.TaskGrid.GetType().Name == "TextSelectableDataGridView" && page.TaskGrid.ContextMenuStrip is not null,
            "monitoring task table must support text selection and copy menu");
        Check(page.TaskGrid.ContextMenuStrip!.Items["CopySelection"] is ToolStripMenuItem copySelection
              && copySelection.ShortcutKeys == (Keys.Control | Keys.C),
            "the monitoring selection must be copyable with the standard menu action and Ctrl+C");
        Check(Field<ToolTip>(page, "_actionTip").OwnerDraw,
            "monitoring actions must use the themed tooltip renderer");
        Check(page.TaskGrid.Columns.Contains("Actions"), "task actions must live in the row action column");
        Check(!page.TaskGrid.Columns.Contains("Error"), "error diagnostics must not occupy a task-table column");
        Check(!page.TaskGrid.Columns.Contains("DetectionState") && page.TaskGrid.Columns.Contains("Port") && page.TaskGrid.Columns.Contains("ProgId"),
            "server IP, port and ProgID must have separate columns without a detection-state column");
        Check(Convert.ToString(page.TaskGrid.Rows[0].Cells["Server"].Value) == withoutRule.PointSourceServer!.Host
              && Convert.ToString(page.TaskGrid.Rows[0].Cells["Port"].Value) == "135"
              && Convert.ToString(page.TaskGrid.Rows[0].Cells["ProgId"].Value) == withoutRule.PointSourceServer.ProgId,
            "the server column must show only its host, with exact port and ProgID in their own cells");
        Check(page.TaskGrid.Columns["Actions"]!.DisplayIndex == page.TaskGrid.Columns.Count - 1,
            "row actions must remain the rightmost task-table column");
        Check(page.TaskGrid.Rows[0].Cells["PointCount"].InheritedStyle.Alignment == DataGridViewContentAlignment.MiddleCenter
              && page.TaskGrid.Rows[0].Cells["Interval"].InheritedStyle.Alignment == DataGridViewContentAlignment.MiddleCenter,
            "point counts and intervals must be centered in the task table");
        Check(!page.TaskGrid.Columns.Contains("CollectionState") && !page.TaskGrid.Columns.Contains("LastTrigger"),
            "task list must omit the removed collection-state and last-trigger columns");
        Check(page.TaskGrid.Columns["StartedAt"]!.HeaderText == "任务启动时间",
            "the task list must label its start timestamp as task start time");
        Check(Convert.ToString(page.TaskGrid.Rows[0].Cells["StartedAt"].Value)
            == snapshot.DetectionStartedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
            "a running task without a trigger rule must display its task start time, not a blank detection timestamp");
        var refreshTasks = Descendants(page).OfType<Button>()
            .FirstOrDefault(button => button.Name == "RefreshMonitoringTasksButton");
        Check(refreshTasks is not null && Descendants(page).OfType<Button>().Count() == 2,
            "task-list header must have a refresh button while the page toolbar retains only new-task creation");
        if (refreshTasks is not null)
        {
            var theme = typeof(MonitoringPage).Assembly.GetType("DComEasy.App.UiTheme")!;
            var accent = (Color)theme.GetField("Accent", System.Reflection.BindingFlags.Static | PrivateInstance)!.GetValue(null)!;
            var surface = (Color)theme.GetField("Surface", System.Reflection.BindingFlags.Static | PrivateInstance)!.GetValue(null)!;
            var hover = (Color)theme.GetField("NavigationSelected", System.Reflection.BindingFlags.Static | PrivateInstance)!.GetValue(null)!;
            var foreground = refreshTasks.GetType().GetProperty("EffectiveForegroundColor", PrivateInstance)!;
            var background = refreshTasks.GetType().GetProperty("EffectiveBackgroundColor", PrivateInstance)!;
            var border = refreshTasks.GetType().GetProperty("EffectiveBorderColor", PrivateInstance)!;
            Check((Color)foreground.GetValue(refreshTasks)! == accent
                  && (Color)background.GetValue(refreshTasks)! == surface
                  && (Color)border.GetValue(refreshTasks)! == surface,
                "task-list refresh must use the same blue, borderless icon-action style as task row icons");
            using var refreshImage = new Bitmap(refreshTasks.Width, refreshTasks.Height);
            refreshTasks.DrawToBitmap(refreshImage, new Rectangle(Point.Empty, refreshImage.Size));
            if (Environment.GetEnvironmentVariable("DCOMEASY_REFRESH_ICON_PREVIEW") is { Length: > 0 } refreshPreview)
                refreshImage.Save(refreshPreview, System.Drawing.Imaging.ImageFormat.Png);
            Check(Enumerable.Range(refreshImage.Width / 4, refreshImage.Width / 2).Any(x =>
                    Enumerable.Range(refreshImage.Height / 4, refreshImage.Height / 2).Any(y =>
                        refreshImage.GetPixel(x, y).ToArgb() == accent.ToArgb())),
                "task-list refresh must paint a visible standard blue refresh glyph");
            var glyphScale = refreshTasks.DeviceDpi / 96f;
            var rightArc = new Rectangle(refreshImage.Width / 2 + (int)Math.Round(6 * glyphScale),
                refreshImage.Height / 2 - (int)Math.Round(2 * glyphScale),
                (int)Math.Round(5 * glyphScale), (int)Math.Round(5 * glyphScale));
            Check(Enumerable.Range(rightArc.Left, rightArc.Width).Any(x =>
                    Enumerable.Range(rightArc.Top, rightArc.Height).Any(y =>
                        refreshImage.GetPixel(x, y).ToArgb() == accent.ToArgb())),
                "browser-style refresh glyph must carry its circular stroke through the right midpoint");
            typeof(Control).GetMethod("OnMouseEnter", PrivateInstance)!.Invoke(refreshTasks, [EventArgs.Empty]);
            Check((Color)background.GetValue(refreshTasks)! == hover
                  && (Color)foreground.GetValue(refreshTasks)! == accent,
                "task-list refresh hover must use the row-action highlight without changing the blue icon");
            var refreshCount = 0;
            typeof(MonitoringPage).GetEvent("RefreshRequested", PrivateInstance)!.GetAddMethod(true)!
                .Invoke(page, [new Action(() => refreshCount++)]);
            typeof(Control).GetMethod("OnClick", PrivateInstance)!
                .Invoke(refreshTasks, [EventArgs.Empty]);
            Check(refreshCount == 1, "task-list refresh button must request one disk reload");
        }
        var actionType = typeof(MonitoringPage).Assembly.GetType("DComEasy.App.Monitoring.MonitoringRowAction")!;
        var invoke = typeof(MonitoringPage).GetMethod("InvokeRowAction", PrivateInstance)!;
        var canExecute = typeof(MonitoringPage).GetMethod("CanExecute", PrivateInstance)!;
        bool Can(Guid id, string action) => (bool)canExecute.Invoke(page, [id, Enum.Parse(actionType, action)])!;
        var second = withoutRule with { TaskId = Guid.NewGuid(), Name = "second",
            Trigger = new MonitoringTriggerDraft(true, "A", NumericComparison.LessThan, 1) };
        page.RefreshData([withoutRule, second], []); page.SelectTask(withoutRule.TaskId);
        Guid? requested = null;
        typeof(MonitoringPage).GetEvent("StartDetectionRequested", PrivateInstance)!.GetAddMethod(true)!.Invoke(page,
            new object[] { (Action<Guid>)(id => requested = id) });
        var rectangles = (Rectangle[])typeof(MonitoringPage).GetMethod("ActionBounds", PrivateInstance)!.Invoke(page,
            [new Rectangle(0, 0, page.TaskGrid.Columns["Actions"]!.Width, 42)])!;
        Check(rectangles.Length == 5 && rectangles.All(bounds => bounds.Width <= 36),
            "row actions must be five compact icon targets, without the removed Events/reports action");
        invoke.Invoke(page, [second.TaskId, Enum.Parse(actionType, "Start")]);
        Check(requested == second.TaskId, "row action dispatch must target its specified task, not the selected row");
        typeof(MonitoringPage).GetField("_keyboardAction", PrivateInstance)!.SetValue(page, 2);
        requested = null; page.TaskGrid.CurrentCell = page.TaskGrid.Rows[0].Cells["Actions"];
        typeof(DataGridView).GetMethod("OnKeyDown", PrivateInstance)!.Invoke(page.TaskGrid, [new KeyEventArgs(Keys.Enter)]);
        Check(requested is null, "keyboard Start must not dispatch for a task without a configured trigger");
        page.TaskGrid.CurrentCell = page.TaskGrid.Rows[1].Cells["Actions"];
        typeof(DataGridView).GetMethod("OnKeyDown", PrivateInstance)!.Invoke(page.TaskGrid, [new KeyEventArgs(Keys.Enter)]);
        Check(requested == second.TaskId, "keyboard actions must target their own focused runnable row");
        foreach (var trigger in new MonitoringTriggerDraft?[]
                 {
                     new(false, "A", NumericComparison.LessThan, 1),
                     new(true, null, NumericComparison.LessThan, 1),
                     new(true, "B-missing", NumericComparison.LessThan, 1),
                     new(true, "A", NumericComparison.LessThan, null)
                 })
        {
            var incomplete = second with { Trigger = trigger };
            page.RefreshData([withoutRule, incomplete], []);
            requested = null;
            invoke.Invoke(page, [incomplete.TaskId, Enum.Parse(actionType, "Start")]);
            Check(!Can(incomplete.TaskId, "Start") && requested is null && Can(incomplete.TaskId, "Trend"),
                "a disabled or incomplete trigger must block task start without disabling trend viewing");
        }
        page.RefreshData([withoutRule, second], [state with { TaskId = second.TaskId }]);
        requested = null; invoke.Invoke(page, [second.TaskId, Enum.Parse(actionType, "Start")]);
        Check(requested is null && !Can(second.TaskId, "Configure") && !Can(second.TaskId, "Delete") && Can(second.TaskId, "Stop"),
            "running collection must block edit, delete and duplicate start");
        Check(Can(withoutRule.TaskId, "Trend") && !Can(withoutRule.TaskId, "Start"),
            "idle task without a trigger must allow trend viewing but not task start");
        page.RefreshData([withoutRule, second], [state with { TaskId = second.TaskId, CollectionState = MonitoringCollectionState.Starting }]);
        Check(!Can(second.TaskId, "Configure") && !Can(second.TaskId, "Delete") && !Can(second.TaskId, "Start")
              && Can(second.TaskId, "Stop") && Can(second.TaskId, "Trend"),
            "task preparation must be view-only but allow stopping");
        var failedBeforeStart = state with { TaskId = second.TaskId, CollectionState = MonitoringCollectionState.Faulted,
            TaskStartedAtUtc = null, RunId = null, DetectionState = MonitoringDetectionState.NotStarted,
            Error = "Task requirements are not met" };
        page.RefreshData([withoutRule, second], [failedBeforeStart]);
        Guid? stopRequested = null;
        typeof(MonitoringPage).GetEvent("StopDetectionRequested", PrivateInstance)!.GetAddMethod(true)!
            .Invoke(page, [new Action<Guid>(id => stopRequested = id)]);
        invoke.Invoke(page, [second.TaskId, Enum.Parse(actionType, "Stop")]);
        Check(!Can(second.TaskId, "Stop") && stopRequested is null && Can(second.TaskId, "Start")
              && Can(second.TaskId, "Configure") && Can(second.TaskId, "Delete"),
            "a failed start without a real acquisition run must not enable or dispatch Stop");
        page.RefreshData([withoutRule, second], [failedBeforeStart with { TaskStartedAtUtc = snapshot.DetectionStartedAtUtc }]);
        invoke.Invoke(page, [second.TaskId, Enum.Parse(actionType, "Stop")]);
        Check(Can(second.TaskId, "Stop") && stopRequested == second.TaskId,
            "a fault after real acquisition must retain Stop even when detection has cleared its RunId");
        using var trend = page.CreateTrendControl(withoutRule, snapshot.Batches);
        Check(trend.Series.Select(series => series.ItemId).SequenceEqual(new[] { "A", "B" }),
            "trend must contain every task point in stable task order");
        Check(trend.Series.Select(series => series.Color).Distinct().Count() == 2,
            "trend points must have stable distinguishable colors");
        Check(trend.Series.All(series => series.RangeStartUtc == trend.RangeStartUtc
                                         && series.RangeEndUtc == trend.RangeEndUtc),
            "all point plots must share one client-sampling time axis");
        Check(trend.Series.Single(series => series.ItemId == "B").Segments.Count == 2,
            "bad quality or failed reads must break trend line segments");
        var allValid = snapshot.Batches.Select(batch => batch with
        {
            Samples = batch.Samples.Select(sample => sample.ItemId == "B" && !sample.IsUsable
                ? sample with { DisplayValue = "11", RawType = "Int32", NumericValue = 11, Quality = 0xC0,
                    OpcTimestamp = batch.SampledAtUtc, Error = null }
                : sample).ToArray()
        }).ToArray();
        trend.SetData(withoutRule, allValid);
        Check(trend.Series.Count == 2 && trend.Series.All(series => series.Segments is [{ Count: 3 }]),
            "two valid task points must each form a continuous line on the shared chart");
        trend.SetData(withoutRule, snapshot.Batches);
        using var sparse = page.CreateTrendControl(withoutRule, [snapshot.Batches[0], snapshot.Batches[^1] with
            { SampledAtUtc = snapshot.Batches[0].SampledAtUtc.AddSeconds(10) }]);
        Check(sparse.Series.First().Segments.Count == 2, "missed sampling rounds must break normal trend lines");
        Check(sparse.AutoScroll, "many-point trends must remain accessible by scrolling");
        trend.Size = new Size(800, 480);
        trend.SetData(withoutRule with { Points = [withoutRule.Points[0]] }, snapshot.Batches);
        var singleHeight = trend.AutoScrollMinSize.Height;
        trend.SetData(withoutRule, snapshot.Batches);
        Check(trend.Size == new Size(800, 480) && singleHeight == 0 && trend.AutoScrollMinSize.Height == 0,
            "all task series must overlay one chart without adding scrolling subplots");
        var minuteStart = snapshot.Batches[0].SampledAtUtc;
        var minuteBatches = Enumerable.Range(0, 7).Select(index => snapshot.Batches[0] with
        {
            RoundId = index + 1, RoundStartedAtUtc = minuteStart.AddMinutes(index),
            SampledAtUtc = minuteStart.AddMinutes(index)
        }).ToArray();
        using var windowedTrend = page.CreateTrendControl(withoutRule with { SamplingIntervalSeconds = 60 }, minuteBatches);
        Check(windowedTrend.RangeStartUtc == minuteStart.AddMinutes(5)
              && windowedTrend.RangeEndUtc == minuteStart.AddMinutes(6)
              && windowedTrend.Series.All(series => series.Segments.Sum(segment => segment.Count) == 2),
            "new live trends must show only the latest minute without discarding the underlying samples");
        var setVisibleWindow = typeof(MonitoringTrendControl).GetMethod("SetVisibleWindow", PrivateInstance);
        Check(setVisibleWindow is not null, "live chart must support changing its visible duration without restarting acquisition");
        if (setVisibleWindow is not null)
        {
            setVisibleWindow.Invoke(windowedTrend, [TimeSpan.FromMinutes(5)]);
            Check(windowedTrend.RangeStartUtc == minuteStart.AddMinutes(1)
                  && windowedTrend.RangeEndUtc == minuteStart.AddMinutes(6)
                  && windowedTrend.Series.All(series => series.Segments.Sum(segment => segment.Count) == 6),
                "switching to five minutes must immediately reveal retained samples on the same chart");
            setVisibleWindow.Invoke(windowedTrend, [TimeSpan.FromMinutes(1)]);
            Check(windowedTrend.RangeStartUtc == minuteStart.AddMinutes(5)
                  && windowedTrend.Series.All(series => series.Segments.Sum(segment => segment.Count) == 2),
                "switching back to one minute must keep the current stream and latest axis end");
        }
        var firstPlot = (Rectangle)typeof(MonitoringTrendControl).GetMethod("PlotBounds", PrivateInstance)!.Invoke(trend, [0])!;
        Check(firstPlot.Height >= 390 && firstPlot.Bottom >= 430
              && firstPlot == (Rectangle)typeof(MonitoringTrendControl).GetMethod("PlotBounds", PrivateInstance)!.Invoke(trend, [1])!,
            "a plot must use the available drawing height instead of a thin strip at the top");
        using var manyPointsTrend = page.CreateTrendControl(withoutRule with
        {
            Points = [.. withoutRule.Points, new MonitoringPoint("Point C", "C"),
                new MonitoringPoint("Point D", "D"), new MonitoringPoint("Point E", "E")]
        }, snapshot.Batches);
        manyPointsTrend.Size = new Size(800, 480);
        var manyPointsPlot = (Rectangle)typeof(MonitoringTrendControl).GetMethod("PlotBounds", PrivateInstance)!
            .Invoke(manyPointsTrend, [0])!;
        Check(manyPointsTrend.Series.Count == 5 && manyPointsPlot.Top == 16 && manyPointsPlot.Height == 416,
            "many-point live charts must not reserve vertical space for a persistent legend");
        using (var bitmap = new Bitmap(400, 300))
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.White);
            var start = snapshot.Batches[0].SampledAtUtc;
            var marked = trend.Series[0] with { RangeStartUtc = start, RangeEndUtc = start.AddSeconds(10),
                Segments = [new MonitoringTrendPoint[] { new(start, .5), new(start.AddSeconds(5), .5), new(start.AddSeconds(10), .5) }], GapsUtc = [] };
            typeof(MonitoringTrendControl).GetMethod("DrawSeries", PrivateInstance)!
                .Invoke(trend, [graphics, marked, new Rectangle(100, 50, 200, 200), new MonitoringNumericRange(-.5D, 1.5D), true]);
            Check(bitmap.GetPixel(200, 152).ToArgb() == marked.Color.ToArgb()
                  && bitmap.GetPixel(150, 152).ToArgb() != marked.Color.ToArgb(),
                "sample dots must visibly extend beyond the connecting line, not use the same thickness");
            Check(!Enumerable.Range(145, 110).Any(x => Enumerable.Range(110, 30)
                    .Any(y => bitmap.GetPixel(x, y).ToArgb() == marked.Color.ToArgb())),
                "live charts must not draw inline sample time/value labels");
        }
        var range = (MonitoringNumericRange)typeof(MonitoringTrendControl).GetMethod("ValueRange", PrivateInstance)!.Invoke(trend, null)!;
        var hoverPoint = trend.Series[0].Segments.SelectMany(segment => segment).ElementAt(1);
        var hoverX = firstPlot.Left + (int)((hoverPoint.TimeUtc - trend.RangeStartUtc).TotalSeconds
            / (trend.RangeEndUtc - trend.RangeStartUtc).TotalSeconds * firstPlot.Width);
        var hoverY = firstPlot.Bottom - (int)((hoverPoint.Value - range.Minimum) / (range.Maximum - range.Minimum) * firstPlot.Height);
        var showSample = typeof(MonitoringTrendControl).GetMethod("ShowSample", PrivateInstance)!;
        showSample.Invoke(trend, [trend, new MouseEventArgs(MouseButtons.None, 0, hoverX, hoverY, 0)]);
        var sampleTip = Field<ToolTip>(trend, "_sampleTip");
        var sampleDetail = sampleTip.GetToolTip(trend) ?? "";
        Check(sampleDetail.Contains("Point, \"A\"") && sampleDetail.Contains("Point B")
              && !sampleDetail.Contains("(A)") && !sampleDetail.Contains("(B)")
              && sampleDetail.Contains(hoverPoint.TimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff"))
              && sampleDetail.Contains(hoverPoint.Value.ToString("G8")) && sampleDetail.Contains("读取失败"),
            "hovering a sample must show each point's name without redundant ItemID parentheses");
        var drawSampleTip = typeof(MonitoringTrendControl).GetMethod("DrawSampleTip", PrivateInstance);
        Check(sampleTip.OwnerDraw && drawSampleTip is not null,
            "hover details must use custom drawing for per-point curve colors");
        if (drawSampleTip is not null)
        {
            var popup = new PopupEventArgs(trend, trend, false, Size.Empty);
            trend.Width = 500;
            typeof(ToolTip).GetMethod("OnPopup", PrivateInstance)!.Invoke(sampleTip, [popup]);
            Check(popup.ToolTipSize.Width > trend.Width || Screen.FromControl(trend).WorkingArea.Width <= trend.Width,
                "a floating tip must use available screen space for all four columns on narrow charts");
            trend.Width = 800;
            using var image = new Bitmap(popup.ToolTipSize.Width, popup.ToolTipSize.Height);
            using var graphics = Graphics.FromImage(image);
            drawSampleTip.Invoke(trend, [graphics, new Rectangle(0, 0, image.Width, image.Height), sampleDetail]);
            bool HasCurveColor(Color color, int firstY, int lastY) => Enumerable.Range(5, 30)
                .Any(x => Enumerable.Range(firstY, lastY - firstY)
                    .Any(y => image.GetPixel(x, y).ToArgb() == color.ToArgb()));
            Check(HasCurveColor(trend.Series[0].Color, image.Height / 2, image.Height * 3 / 4)
                  && HasCurveColor(trend.Series[1].Color, image.Height * 3 / 4, image.Height),
                "each hover row must carry the matching plotted curve color");
        }
        var originalHoverLanguage = DComEasy.Core.Localization.UiText.Culture.Name;
        try
        {
            foreach (var (culture, timeLabel, columns, failure) in new[]
                     { ("zh-CN", "客户端采样时间：", "点位名称\t数值\t服务器时间戳\t质量码", "读取失败"),
                       ("en-US", "Client sampling time: ", "Point name\tValue\tServer timestamp\tQuality", "Read failed") })
            {
                DComEasy.Core.Localization.UiText.Select(culture);
                showSample.Invoke(trend, [trend, new MouseEventArgs(MouseButtons.None, 0, hoverX, hoverY, 0)]);
                var lines = (sampleTip.GetToolTip(trend) ?? "").Split('\n');
                var serverTime = hoverPoint.TimeUtc.AddMilliseconds(-5).ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff");
                Check(lines.Length == 4
                      && lines[0] == timeLabel + hoverPoint.TimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff")
                      && lines[1] == columns
                      && lines[2] == $"Point, \"A\"\t0.8\t{serverTime}\t0x00C0"
                      && lines[3] == $"Point B\t{failure}\t—\t0x0000",
                    $"{culture}: hover must distinguish client time from each point's server timestamp and quality");

                trend.SetData(withoutRule with { Points = [withoutRule.Points[0]] }, snapshot.Batches);
                var singleRange = (MonitoringNumericRange)typeof(MonitoringTrendControl)
                    .GetMethod("ValueRange", PrivateInstance)!.Invoke(trend, null)!;
                var singleY = firstPlot.Bottom - (int)((hoverPoint.Value - singleRange.Minimum)
                    / (singleRange.Maximum - singleRange.Minimum) * firstPlot.Height);
                showSample.Invoke(trend, [trend, new MouseEventArgs(MouseButtons.None, 0, hoverX, singleY, 0)]);
                lines = (sampleTip.GetToolTip(trend) ?? "").Split('\n');
                Check(lines.Length == 3 && lines[0] == timeLabel
                      + hoverPoint.TimeUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff")
                      && lines[1] == columns && lines[2] == $"Point, \"A\"\t0.8\t{serverTime}\t0x00C0",
                    $"{culture}: a single point must retain the server timestamp and quality");
                trend.SetData(withoutRule, snapshot.Batches);
            }
        }
        finally { DComEasy.Core.Localization.UiText.Select(originalHoverLanguage); }
        try
        {
            DComEasy.Core.Localization.UiText.Select("zh-CN");
            trend.SetData(withoutRule with { Points = [.. withoutRule.Points, new MonitoringPoint("Point C", "C")] },
                snapshot.Batches);
            showSample.Invoke(trend, [trend, new MouseEventArgs(MouseButtons.None, 0, hoverX, hoverY, 0)]);
            Check((sampleTip.GetToolTip(trend) ?? "").Contains("Point C\t缺失采样\t—\t—"),
                "missing points must not borrow a timestamp or report a fabricated quality code");

            var earlier = hoverPoint.TimeUtc.AddDays(-1).AddMilliseconds(-247);
            var poorQuality = snapshot.Batches.Select(batch => batch.RoundId == 2 ? batch with
            {
                Samples = batch.Samples.Select(sample => sample.ItemId == "B"
                    ? sample with { Error = null, Quality = 0x0044, OpcTimestamp = earlier, NumericValue = 11 } : sample).ToArray()
            } : batch).ToArray();
            trend.SetData(withoutRule, poorQuality);
            showSample.Invoke(trend, [trend, new MouseEventArgs(MouseButtons.None, 0, hoverX, hoverY, 0)]);
            var badRow = $"Point B\t质量无效\t{earlier.ToLocalTime():yyyy-MM-dd HH:mm:ss.fff}\t0x0044";
            Check((sampleTip.GetToolTip(trend) ?? "").Contains(badRow),
                "bad quality must retain that point's own timestamp and complete quality code");
            trend.SetData(withoutRule with { Points = [withoutRule.Points[1]] }, poorQuality);
            showSample.Invoke(trend, [trend, new MouseEventArgs(MouseButtons.None, 0, hoverX, firstPlot.Bottom - 9, 0)]);
            Check((sampleTip.GetToolTip(trend) ?? "").Contains(badRow),
                "hovering the error marker alone must expose the failed point's diagnostics");
            trend.SetData(withoutRule with { Points = [withoutRule.Points[1]] }, poorQuality[..2]);
            showSample.Invoke(trend, [trend, new MouseEventArgs(MouseButtons.None, 0, firstPlot.Right, firstPlot.Bottom - 9, 0)]);
            Check((sampleTip.GetToolTip(trend) ?? "").Contains(badRow),
                "the newest point must still show its diagnostics on the right edge of the plot");
        }
        finally { DComEasy.Core.Localization.UiText.Select(originalHoverLanguage); }
        trend.SetData(withoutRule, snapshot.Batches);
        showSample.Invoke(trend, [trend, new MouseEventArgs(MouseButtons.None, 0, firstPlot.Left + firstPlot.Width / 2,
            firstPlot.Top + firstPlot.Height / 2, 0)]);
        Check(string.IsNullOrEmpty(sampleTip.GetToolTip(trend)), "empty chart areas must not display unrelated sample details");
        var editorType = typeof(MonitoringPage).Assembly.GetType("DComEasy.App.Monitoring.MonitoringTaskEditorDialog")!;
        using var editor = (Form)Activator.CreateInstance(editorType, PrivateInstance, null, [withoutRule, null], null)!;
        foreach (var field in new[] { "_triggerPoint", "_comparison" })
        {
            var combo = Field<ComboBox>(editor, field);
            Check(combo.DrawMode == DrawMode.OwnerDrawFixed && combo.FlatStyle == FlatStyle.Flat,
                "task configuration dropdowns must use the existing themed input surface rather than native borders");
        }
        foreach (var field in new[] { "_interval", "_pre", "_post" })
        {
            var input = editorType.GetField(field, PrivateInstance)?.GetValue(editor);
            Check(input is TextBox text && text.Margin.Left >= 8 && text.Margin.Right >= 6
                  && text.BorderStyle == BorderStyle.None,
                "second fields must support direct text entry without spinner buttons, retaining the shared input shell");
        }
        Check(Descendants(editor).Count(control => control.GetType().Name == "HelpHintIcon") == 3,
            "each second field must provide the existing hover help icon");
        if (editorType.GetField("_interval", PrivateInstance)!.GetValue(editor) is TextBox intervalText)
        {
            intervalText.Text = "0";
            var validation = Field<TextBox>(editor, "_inputError");
            Check(validation.Text.Contains("1") && validation.Text.Contains("3600") && !((Button)editor.AcceptButton!).Enabled,
                "out-of-range input must show its permitted interval and block saving");
            intervalText.Text = "1.5";
            Check(validation.Text.Length > 0 && !((Button)editor.AcceptButton!).Enabled,
                "fractional second inputs must receive explicit feedback, not be truncated");
            intervalText.Text = "1";
            Field<TextBox>(editor, "_post").Text = "61";
            Check(validation.Text.Contains("60") && !((Button)editor.AcceptButton!).Enabled,
                "post-trigger input must report its sixty-second limit");
            Field<TextBox>(editor, "_post").Text = "60";
            Check(validation.Text.Length == 0 && ((Button)editor.AcceptButton!).Enabled,
                "correcting all second inputs must clear feedback and re-enable saving");
            var threshold = Field<TextBox>(editor, "_threshold");
            threshold.Text = "9007199254740993";
            Check(validation.Text.Length > 0 && !((Button)editor.AcceptButton!).Enabled,
                "the editor must not silently round a threshold to a different counter value");
            threshold.Text = "9007199254740992";
            Check(validation.Text.Length == 0 && ((Button)editor.AcceptButton!).Enabled,
                "a representable large threshold must remain valid");
            threshold.Clear();
        }
        Check(Field<ComboBox>(editor, "_comparison").Items.Cast<object>().Contains("="),
            "numeric comparison settings must allow selecting equality");
        editorType.GetMethod("Save", PrivateInstance)!.Invoke(editor, null);
        var edited = (MonitoringTaskDraft)editorType.GetProperty("Definition", PrivateInstance)!.GetValue(editor)!;
        Check(edited.PointSourceServer == withoutRule.PointSourceServer && edited.Points.SequenceEqual(withoutRule.Points),
            "saving configuration must preserve server port, CLSID and point display names");
        Check(edited.SamplingIntervalSeconds == 1 && edited.PreTriggerSeconds == 60 && edited.PostTriggerSeconds == 60,
            "direct entry must preserve the configured interval and valid event windows");

        var emptyDraft = new MonitoringTaskDraft(Guid.NewGuid(), "empty", [], 1, null, 60, 60, "", DateTimeOffset.UtcNow);
        using var blankEditor = (Form)Activator.CreateInstance(editorType, PrivateInstance, null, [emptyDraft, null], null)!;
        Field<TextBox>(blankEditor, "_name").Text = "empty";
        editorType.GetMethod("Save", PrivateInstance)!.Invoke(blankEditor, null);
        var blank = (MonitoringTaskDraft)editorType.GetProperty("Definition", PrivateInstance)!.GetValue(blankEditor)!;
        Check(blank.Points.Count == 0 && blank.PointSourceServer is null, "empty editor must save without connection or points");
        var creationType = typeof(MonitoringPage).Assembly.GetType("DComEasy.App.Monitoring.MonitoringTaskCreationDialog");
        Check(creationType is not null, "new task must open a dedicated name-only creation dialog rather than the configuration editor");
        if (creationType is not null)
        {
            foreach (var seed in new MonitoringTaskDraft?[] { null, withoutRule })
            {
                using var creation = (Form)Activator.CreateInstance(creationType, PrivateInstance, null, [seed], null)!;
                Check(Descendants(creation).OfType<TextBox>().Count() == 1,
                    "task creation must ask only for the task name");
                Check(!Descendants(creation).Any(control => control is DataGridView or NumericUpDown or ComboBox or CheckBox),
                    "task creation must not expose point, sampling or trigger configuration");
                Field<TextBox>(creation, "_name").Text = "created task";
                creationType.GetMethod("Save", PrivateInstance)!.Invoke(creation, null);
                var created = (MonitoringTaskDraft)creationType.GetProperty("Definition", PrivateInstance)!.GetValue(creation)!;
                Check(created.Name == "created task" && (seed is null ? created.Points.Count == 0
                    : created.Points.SequenceEqual(seed.Points) && created.PointSourceServer == seed.PointSourceServer),
                    "creation must save an empty task or preserve the points supplied by the node context menu");
                Check(created.PreTriggerSeconds == 30 && created.PostTriggerSeconds == 30,
                    "new tasks must default to thirty seconds before and after the trigger");
                Check(created.Trigger is null && created.OutputDirectory.Length == 0,
                    "new task creation must defer trigger and report configuration until after creation");
            }
        }
        Check(Descendants(editor).OfType<DataGridView>().Any() && Descendants(editor).Count(control => control.GetType().Name == "HelpHintIcon") == 3,
            "the saved task configuration editor must retain point management and all sampling/window settings");
        using var emptyTrend = page.CreateTrendControl(blank, []);
        Check(emptyTrend.Series.Count == 0, "empty task trends must open without fabricated point data");

        using var form = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector());
        var tabs = Field<TabControl>(form, "MainTabs");
        var nodes = Field<TreeView>(form, "OpcNodesTree");
        var monitors = Field<DataGridView>(form, "OpcValueGrid");
        Check(tabs.TabPages.Cast<TabPage>().Any(tab => tab.Name == "MonitoringPageTab"),
            "main navigation must include the monitoring task page");
        Check(nodes.ContextMenuStrip!.Items.Cast<ToolStripItem>()
                  .Any(item => item.Name == "AddNodeToMonitoringTask"),
            "node browser context menu must append add-to-monitoring without replacing existing actions");
        Check(monitors.ContextMenuStrip!.Items.Cast<ToolStripItem>()
                  .Any(item => item.Name == "AddMonitorToMonitoringTask"),
            "monitor list context menu must append add-to-monitoring without replacing existing actions");
    }

    private static void CheckMonitoringVisual()
    {
        var directory = Path.Combine(Path.GetTempPath(), "DComEasy-validation", "monitoring-validation", "screenshots");
        Directory.CreateDirectory(directory);
        var snapshot = MonitoringReportSnapshot();
        var definition = MonitoringTaskDraft.FromDefinition(new MonitoringTaskDefinition(snapshot.TaskId, snapshot.TaskName, snapshot.Server,
            snapshot.Points, 1, snapshot.Trigger.Rule, 60, 60, snapshot.OutputDirectory, "opc-user", snapshot.DetectionStartedAtUtc));
        var state = new MonitoringRunState(snapshot.TaskId, snapshot.RunId, MonitoringCollectionState.Collecting,
            MonitoringDetectionState.CollectingPostTrigger, snapshot.DetectionStartedAtUtc,
            snapshot.ActualEndUtc, snapshot.Trigger.TriggeredAtUtc, "单点读取失败：完整错误示例，可右键复制。")
        { TaskStartedAtUtc = snapshot.DetectionStartedAtUtc };
        using var host = new Form { Size = new Size(1180, 740), Text = "Monitoring validation" };
        using var page = new MonitoringPage([definition], [state]);
        host.Controls.Add(page); host.Show(); page.SelectTask(definition.TaskId);
        CheckMonitoringPointerActions(page, definition, state);
        page.RefreshData([definition], [state]); page.SelectTask(definition.TaskId);
        typeof(MonitoringPage).GetMethod("SetHistory", PrivateInstance)!.Invoke(page,
            [new MonitoringEventIndexEntry[]
            {
                new(Guid.NewGuid(), definition.TaskId, MonitoringEventState.Completed,
                    PdfPath: Path.Combine(Path.GetTempPath(), "DComEasy-validation", "archive", "event", "监测报告.pdf"))
            }]);
        Capture(host, "task-page");
        var assembly = typeof(MonitoringPage).Assembly;
        var browser = new MonitoringPointBrowserSession(snapshot.Server, (_, _) => Task.FromResult(
            new OpcNodeResult([new(1, null, "Temperature", "Line1.Temp"), new(2, null, "Pressure", "Line1.Pressure")])));
        foreach (var (type, args) in new (string, object[])[]
        {
            ("MonitoringPointPickerDialog", [browser, Array.Empty<MonitoringPoint>(), 64]),
            ("AddToMonitoringTaskDialog", [snapshot.Server, new[] { definition }])
        })
        {
            using var picker = (Form)Activator.CreateInstance(assembly.GetType("DComEasy.App.Monitoring." + type)!,
                PrivateInstance, null, args, null)!;
            picker.Show(host);
            Capture(picker, type);
            if (Descendants(picker).OfType<DataGridView>().SingleOrDefault() is { } targets)
                Check(targets.Columns[0].HeaderText != "Selected" && targets.Columns.GetColumnsWidth(DataGridViewElementStates.Visible) <= targets.ClientSize.Width,
                    "destination checkbox needs a localized heading and all destination columns must fit");
            var footer = ((Control)picker.AcceptButton!).Parent!;
            var buttons = footer.Controls.OfType<Button>().OrderBy(button => button.Left).ToArray();
            Check(buttons.Length == 3 && buttons.All(button => footer.ClientRectangle.Contains(button.Bounds))
                && buttons[0].Right < buttons[1].Left && buttons[1].Right < buttons[2].Left,
                $"{type}: auxiliary, cancel and add actions need distinct visible targets");
        }
        var creationType = assembly.GetType("DComEasy.App.Monitoring.MonitoringTaskCreationDialog")!;
        MonitoringTaskDraft? createdFromPage = null;
        typeof(MonitoringPage).GetEvent("SaveRequested", PrivateInstance)!.GetAddMethod(nonPublic: true)!
            .Invoke(page, [new Action<MonitoringTaskDraft>(draft => createdFromPage = draft)]);
        using (var closeCreation = new System.Windows.Forms.Timer { Interval = 10 })
        {
            closeCreation.Tick += (_, _) =>
            {
                var dialog = host.OwnedForms.FirstOrDefault(form => form.Modal);
                if (dialog is null) return;
                closeCreation.Stop();
                Check(dialog.GetType() == creationType, "New task must route to the name-only creation dialog");
                Capture(dialog, "task-creation");
                var name = Field<TextBox>(dialog, "_name");
                Check(Descendants(dialog).OfType<TextBox>().Count() == 1,
                    "the actual creation entry must display only the task name input");
                name.Text = "new empty task";
                dialog.GetType().GetMethod("Save", PrivateInstance)!.Invoke(dialog, null);
            };
            closeCreation.Start();
            page.NewTaskButton.PerformClick();
        }
        Check(createdFromPage is { Points.Count: 0, Trigger: null } && createdFromPage.Name == "new empty task",
            "New task must save an empty unconfigured task without requiring points or a trigger");
        var editorType = assembly.GetType("DComEasy.App.Monitoring.MonitoringTaskEditorDialog")!;
        using var editor = (Form)Activator.CreateInstance(editorType, PrivateInstance, null, [definition, null], null)!;
        editor.Show(host); Capture(editor, "task-editor");
        var connection = Field<TextBox>(editor, "_connection");
        var summary = connection.Parent!;
        var fields = (TableLayoutPanel)summary.Parent!;
        var caption = (Label)fields.GetControlFromPosition(0, fields.GetRow(summary))!;
        Check(caption.TextAlign == ContentAlignment.TopLeft
            && Math.Abs(caption.PointToScreen(Point.Empty).Y - connection.PointToScreen(Point.Empty).Y) <= 2,
            "the connection caption must align with the first line of the read-only connection summary");
        var intervalInput = Field<TextBox>(editor, "_interval");
        var intervalText = intervalInput.Text;
        intervalInput.Text = "0";
        Application.DoEvents();
        var inputError = Field<TextBox>(editor, "_inputError");
        Check(inputError.Visible && inputError.TextLength > 0
            && inputError.RectangleToScreen(inputError.ClientRectangle).Bottom < ((Control)editor.AcceptButton!).PointToScreen(Point.Empty).Y,
            "validation must remain visible above the actions");
        Capture(editor, "task-editor-error");
        intervalInput.Text = intervalText;
        Application.DoEvents();
        Check(!inputError.Visible, "a corrected input should release the space occupied by its warning");
        var output = Field<TextBox>(editor, "_output");
        var outputRow = output.Parent!.Parent!;
        Check(outputRow.Height <= 40, "report output field must fit one row and not overlap preceding fields");
        var scroll = Descendants(editor).OfType<Panel>().First(panel => panel.AutoScroll);
        scroll.ScrollControlIntoView(outputRow); Application.DoEvents(); Capture(editor, "task-editor-output");
        foreach (var size in new[] { new Size(880, 800), new Size(700, 580), new Size(1100, 940) })
        {
            editor.Size = size;
            Application.DoEvents();
            foreach (var fieldName in new[] { "_name", "_interval", "_triggerPoint", "_comparison", "_threshold", "_pre", "_post", "_output" })
            {
                var field = Field<Control>(editor, fieldName);
                var shell = field.Parent!;
                scroll.ScrollControlIntoView(shell);
                Application.DoEvents();
                var bounds = shell.RectangleToScreen(shell.ClientRectangle);
                for (var parent = shell.Parent; parent is not null && parent != scroll; parent = parent.Parent)
                {
                    var available = parent.RectangleToScreen(parent.ClientRectangle);
                    Check(available.Contains(bounds),
                        $"editor {size}: {fieldName} input border must fit its {parent.GetType().Name} parent (input={bounds}; available={available})");
                }
                Check(scroll.RectangleToScreen(scroll.ClientRectangle).Contains(bounds),
                    $"editor {size}: scrolling to {fieldName} must expose its entire input border");
            }
        }
        editor.Size = new Size(880, 800);
        scroll.AutoScrollPosition = new Point(0, scroll.VerticalScroll.Maximum);
        Application.DoEvents();
        Check(scroll.RectangleToScreen(scroll.ClientRectangle).Contains(output.Parent!.RectangleToScreen(output.Parent.ClientRectangle)),
            "scrolling to the bottom must expose the complete report directory input border");
        Capture(editor, "task-editor-output");
        var reads = 0;
        var windowType = assembly.GetType("DComEasy.App.Monitoring.MonitoringTrendWindow")!;
        Func<Guid, Task<IReadOnlyList<MonitoringBatch>>> read = _ => { reads++; return Task.FromResult(snapshot.Batches); };
        using var window = (Form)Activator.CreateInstance(windowType, PrivateInstance, null,
            [definition, read, Array.Empty<MonitoringBatch>(), null!], null)!;
        window.Show(host); Application.DoEvents();
        ((Task)windowType.GetMethod("RefreshAsync", PrivateInstance)!.Invoke(window, null)!).GetAwaiter().GetResult();
        Check(reads >= 2 && Field<MonitoringTrendControl>(window, "_chart").Series.Count == 2,
            "open trend window must refresh all task points repeatedly");
        Check(Field<DataGridView>(window, "_samples") is { RowCount: 3, ColumnCount: 3 }, "live sample table must contain all points and rounds");
        Capture(window, "task-trend");
        var tabs = Descendants(window).OfType<TabControl>().Single(); tabs.SelectedIndex = 1;
        Capture(window, "task-samples");
        Field<System.Windows.Forms.Timer>(window, "_timer").Stop();
        var tags = Enumerable.Range(1, 12).Select(n => new MonitoringPoint($"{n}号温度", $"Line1.Temp{n:00}")).ToArray();
        var many = definition with { Points = tags, Name = "多点趋势监测", SamplingIntervalSeconds = 1,
            Trigger = new MonitoringTriggerDraft(true, tags[1].ItemId, NumericComparison.LessThan, 23.70) };
        var start = snapshot.Batches[0].SampledAtUtc;
        var rounds = Enumerable.Range(0, 90).Select(i =>
        {
            var at = start.AddSeconds(i);
            var values = tags.Select((tag, index) =>
            {
                var value = 26.0 - 1.5 * index + Math.Cos((i + 13 * index) / 8.0);
                var bad = index == 2 && i == 69;
                return new MonitoringSample(i, at, at, tag.ItemId, bad ? "" : value.ToString("F2",
                    System.Globalization.CultureInfo.InvariantCulture), "Double", bad ? null : value,
                    bad ? 0 : 0xC0, bad ? null : at.AddMilliseconds(-5), bad ? "读取失败" : null);
            }).ToArray();
            return snapshot.Batches[0] with { RoundId = i, SampledAtUtc = at, Samples = values };
        }).ToArray();
        window.Size = new Size(1586, 992);
        tabs.SelectedIndex = 0;
        var update = windowType.GetMethod("SetData", PrivateInstance)!;
        var three = rounds.Select(b => b with { Samples = b.Samples.Take(3).ToArray() }).ToArray();
        update.Invoke(window, [many with { Points = tags.Take(3).ToArray() }, three]);
        var chart = Field<MonitoringTrendControl>(window, "_chart");
        Application.DoEvents();
        var plot = (Rectangle)chart.GetType().GetMethod("PlotBounds", PrivateInstance)!.Invoke(chart, [0])!;
        var click = typeof(Control).GetMethod("OnMouseClick", PrivateInstance)!;
        click.Invoke(chart, [new MouseEventArgs(MouseButtons.Left, 1, plot.Left + plot.Width * 2 / 3, plot.Top + 30, 0)]);
        Capture(window, "task-paused");
        var link = Field<Rectangle>(chart, "_detailsLink");
        click.Invoke(chart, [new MouseEventArgs(MouseButtons.Left, 1, link.Left + 5, link.Top + 5, 0)]);
        var matrix = Field<DataGridView>(window, "_samples");
        Check(tabs.SelectedIndex == 1 && matrix.SelectedCells.Count == 4 && matrix.CurrentCell?.RowIndex == 69
            && matrix.Rows[69].Cells.Cast<DataGridViewCell>().All(cell => cell.Selected),
            $"the pinned round must select the time and three values in row 69 (tab={tabs.SelectedIndex}, row={matrix.CurrentCell?.RowIndex})");
        update.Invoke(window, [many, rounds]);
        Check(matrix.RowCount == 84 && matrix.ColumnCount == 13 && matrix[12, 0].ToolTipText.Contains("Outside sample limit"),
            "the 1,000-sample limit must mark a partial first round separately from a read fault");
        var badRow = 69 - 6;
        matrix.FirstDisplayedScrollingRowIndex = badRow - 3;
        matrix.CurrentCell = matrix[3, badRow];
        matrix.ClearSelection();
        for (var row = badRow - 1; row <= badRow + 1; row++)
            for (var col = 2; col <= 4; col++) matrix[col, row].Selected = true;
        Capture(window, "task-sample-selection");
        var tsv = matrix.GetClipboardContent()!.GetText(TextDataFormat.UnicodeText);
        Check(tsv.Split("\r\n").Length == 4 && tsv.Contains("\t\t"),
            "the selected three-by-three rectangle must include a header and one empty field");
        window.Close(); editor.Close(); host.Close();

        using var main = new MainForm(new NeverWrite(), new NeverProbe(), new Inspector());
        main.Show();
        var mainTabs = Field<TabControl>(main, "MainTabs");
        var embedded = Field<MonitoringPage>(main, "_monitoringPage");
        embedded.RefreshData([definition], [state]); embedded.SelectTask(definition.TaskId);
        var originalLanguage = DComEasy.Core.Localization.UiText.Culture.Name;
        try
        {
            foreach (var language in new[] { "zh-CN", "en-US" })
            {
                DComEasy.Core.Localization.UiText.Select(language);
                foreach (var size in new[] { new Size(1180, 760), new Size(1672, 941) })
                {
                    main.Size = size;
                    main.WindowState = FormWindowState.Minimized;
                    main.WindowState = FormWindowState.Normal;
                    mainTabs.SelectedIndex = 0; mainTabs.SelectedIndex = 4;
                    Application.DoEvents();
                    var name = $"task-main-{language}-{size.Width}";
                    Capture(main, name);
                    var viewport = mainTabs.Parent!.RectangleToScreen(mainTabs.Parent.ClientRectangle);
                    var help = Field<TextBox>(embedded, "_help");
                Check(Descendants(embedded).Any(c => c.Visible && c.Text == (language == "zh-CN"
                    ? "先创建任务，再添加点位。" : "Create a task, then add points.")),
                    $"{name}: the task heading should only describe the setup order");
                    foreach (var control in new Control[] { embedded.NewTaskButton, embedded.RefreshTasksButton,
                                 embedded.TaskGrid, help })
                    {
                        var bounds = control.RectangleToScreen(control.ClientRectangle);
                        Check(viewport.Contains(bounds), $"{name}: {control.Text} must not be clipped by main viewport (control={bounds}; viewport={viewport})");
                        for (var parent = control.Parent; parent != mainTabs.Parent && parent is not null; parent = parent.Parent)
                            Check(parent.RectangleToScreen(parent.ClientRectangle).Contains(bounds),
                                $"{name}: {control.Text} must fit its {parent.GetType().Name} parent");
                    }
                    var section = embedded.RefreshTasksButton.Parent!;
                    var gridRight = embedded.TaskGrid.RectangleToScreen(embedded.TaskGrid.ClientRectangle).Right;
                    var refreshRight = embedded.RefreshTasksButton.RectangleToScreen(embedded.RefreshTasksButton.ClientRectangle).Right;
                    Check(section.Padding.Top >= embedded.RefreshTasksButton.Bottom
                          && gridRight - refreshRight is >= 0 and <= 6,
                        $"{name}: task refresh action must stay in the list heading and align with the table's right edge");
                    var helpHeight = TextRenderer.MeasureText(help.Text, help.Font,
                        new Size(help.ClientSize.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
                    Check(help.ClientSize.Height >= helpHeight, $"{name}: bottom explanation must show its complete text");
                    help.SelectAll();
                    Check(help.ReadOnly && help.SelectedText == help.Text,
                        $"{name}: complete footer text must remain selectable");
                    help.SelectionLength = 0;
                    Check(embedded.TaskGrid.RectangleToScreen(embedded.TaskGrid.ClientRectangle).Bottom
                          <= help.RectangleToScreen(help.ClientRectangle).Top, $"{name}: table must not cover bottom explanation");
                    Check(embedded.TaskGrid.Height >= 200, $"{name}: task table must retain a usable viewport");
                    Check(embedded.NewTaskButton.RectangleToScreen(embedded.NewTaskButton.ClientRectangle).Bottom
                          < embedded.TaskGrid.RectangleToScreen(embedded.TaskGrid.ClientRectangle).Top,
                        $"{name}: new-task action must fit in the workbench header");
                    foreach (DataGridViewColumn column in embedded.TaskGrid.Columns)
                    {
                        var style = column.HeaderCell.InheritedStyle;
                        var textWidth = TextRenderer.MeasureText(column.HeaderText, style.Font,
                            Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
                        Check(column.Width >= textWidth + style.Padding.Horizontal + 4,
                            $"{name}: header {column.HeaderText} must fit without truncation (width={column.Width}; text={textWidth}; padding={style.Padding.Horizontal})");
                        var textHeight = TextRenderer.MeasureText(column.HeaderText, style.Font,
                            Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Height;
                        Check(embedded.TaskGrid.ColumnHeadersHeight >= textHeight + style.Padding.Vertical + 2,
                            $"{name}: complete header text must fit vertically");
                    }
                    Check(embedded.TaskGrid.Columns.Cast<DataGridViewColumn>().Sum(column => column.Width)
                          <= embedded.TaskGrid.ClientSize.Width + 1,
                        $"{name}: all task columns must fit the page width without horizontal scrolling (viewport={embedded.TaskGrid.ClientSize.Width}; widths={string.Join(",", embedded.TaskGrid.Columns.Cast<DataGridViewColumn>().Select(column => $"{column.Name}:{column.Width}/{column.MinimumWidth}"))})");
                    var actionCell = embedded.TaskGrid.GetCellDisplayRectangle(embedded.TaskGrid.Columns["Actions"]!.Index, 0, false);
                    Check(embedded.TaskGrid.ClientRectangle.Contains(actionCell),
                        $"{name}: rightmost action icons must remain completely visible");
                    var iconTargets = (Rectangle[])typeof(MonitoringPage).GetMethod("ActionBounds", PrivateInstance)!.Invoke(embedded, [actionCell])!;
                    Check(iconTargets.All(target => actionCell.Contains(target)),
                        $"{name}: language changes must not shrink the operation column below all five icon targets");
                    embedded.TaskGrid.FirstDisplayedScrollingColumnIndex = embedded.TaskGrid.Columns.Count - 1;
                    Application.DoEvents();
                    Check(embedded.TaskGrid.GetColumnDisplayRectangle(embedded.TaskGrid.Columns.Count - 1, true).Width
                          >= embedded.TaskGrid.Columns[^1].Width - 2, $"{name}: final trend column must remain reachable by horizontal scrolling");
                    embedded.TaskGrid.FirstDisplayedScrollingColumnIndex = 0;
                }
            }
            embedded.RefreshData(Enumerable.Range(0, 40).Select(i => definition with
                { TaskId = Guid.NewGuid(), Name = $"监测任务 {i + 1}" }).ToArray(), []);
            embedded.TaskGrid.FirstDisplayedScrollingRowIndex = 39;
            Application.DoEvents();
            Check(embedded.TaskGrid.Rows[39].Displayed, "all tasks must remain reachable by vertical scrolling");
            embedded.RefreshData([], []);
            Check(embedded.NewTaskButton.Enabled && embedded.TaskGrid.Rows.Count == 0,
                "empty task page must allow creation without enabling task-specific actions");
            DComEasy.Core.Localization.UiText.Select("zh-CN");
            Capture(main, "task-main-empty");
            Check(embedded.TaskGrid.HorizontalScrollingOffset == 0,
                "empty task page must reset stale horizontal scrolling so its task-name header stays visible");

            // Keep the reload pending so the busy-state focus behavior is observable.
            var refreshStore = Path.Combine(Path.GetTempPath(), "DComEasy-validation", "monitoring-validation", "refresh-focus");
            Directory.CreateDirectory(refreshStore);
            typeof(MainForm).GetField("_monitoringTaskStore", PrivateInstance)!
                .SetValue(main, new MonitoringTaskStore(refreshStore));
            var footerHelp = Field<TextBox>(embedded, "_help");
            footerHelp.SelectionLength = 0;
            Check(embedded.RefreshTasksButton.Focus() && embedded.RefreshTasksButton.Focused,
                "the visible task refresh button must accept keyboard focus before reloading");
            var changes = Field<SemaphoreSlim>(main, "_monitoringChanges");
            var acquired = changes.Wait(0);
            Check(acquired, "the monitoring change gate must be free before the refresh focus check");
            if (acquired)
            {
                Task? reload = null;
                try
                {
                    reload = (Task)typeof(MainForm).GetMethod("ReloadMonitoringTasksAsync", PrivateInstance)!
                        .Invoke(main, null)!;
                    Check(embedded.RefreshTasksButton.Enabled && embedded.RefreshTasksButton.Focused
                          && footerHelp.SelectionLength == 0,
                        "refreshing tasks must keep focus on the refresh action and must not select the footer text");
                    var repeated = (Task)typeof(MainForm).GetMethod("ReloadMonitoringTasksAsync", PrivateInstance)!
                        .Invoke(main, null)!;
                    Check(repeated.IsCompleted, "another refresh click while loading must be ignored");
                }
                finally { changes.Release(); }
                if (reload is not null)
                    PumpUntil(() => reload.IsCompleted, "task reload must finish after the change gate is released");
            }
        }
        finally { DComEasy.Core.Localization.UiText.Select(originalLanguage); }

        void Capture(Form form, string name)
        {
            Application.DoEvents();
            using var bitmap = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            bitmap.Save(Path.Combine(directory, name + ".png"));
        }
    }

    private static void CheckMonitoringPointerActions(MonitoringPage page, MonitoringTaskDraft definition, MonitoringRunState state)
    {
        var second = definition with { TaskId = Guid.NewGuid(), Name = "second task" };
        page.RefreshData([definition, second], []); page.SelectTask(definition.TaskId);
        Application.DoEvents();
        var starts = new List<Guid>();
        var stops = new List<Guid>();
        typeof(MonitoringPage).GetEvent("StartDetectionRequested", PrivateInstance)!.GetAddMethod(true)!
            .Invoke(page, [new Action<Guid>(starts.Add)]);
        typeof(MonitoringPage).GetEvent("StopDetectionRequested", PrivateInstance)!.GetAddMethod(true)!
            .Invoke(page, [new Action<Guid>(stops.Add)]);
        ClickAction(1, 2);
        Check(starts.SequenceEqual(new[] { second.TaskId }),
            "real mouse down/up on Start must execute exactly once for the clicked row, without text selection swallowing it");
        page.RefreshData([definition, second], [state with { TaskId = second.TaskId, DetectionState = MonitoringDetectionState.NotStarted }]);
        ClickAction(1, 2);
        Check(starts.Count == 1, "real mouse input must not execute a disabled Start action");
        ClickAction(1, 3);
        Check(stops.SequenceEqual(new[] { second.TaskId }), "real mouse down/up on Stop must execute the enabled action");
        var actionsCell = page.TaskGrid.GetCellDisplayRectangle(page.TaskGrid.Columns["Actions"]!.Index, 1, false);
        var hoverTargets = (Rectangle[])typeof(MonitoringPage).GetMethod("ActionBounds", PrivateInstance)!.Invoke(page, [actionsCell])!;
        var stopIcon = hoverTargets[3];
        SendMonitoringMouse(0x0200, IntPtr.Zero, new Point(stopIcon.Left + stopIcon.Width / 2, stopIcon.Top + stopIcon.Height / 2));
        Check(page.TaskGrid.Rows[1].Cells["Actions"].ToolTipText == "Stop",
            "hovering the Stop icon must provide its action name even without a text button");
        var folders = new List<string>();
        var folderRequest = typeof(MonitoringPage).GetEvent("OpenReportFolderRequested", PrivateInstance);
        Check(folderRequest is not null, "report counts must expose a folder-opening action instead of an Events/reports button");
        if (folderRequest is not null)
        {
            folderRequest.GetAddMethod(true)!.Invoke(page, [new Action<string>(folders.Add)]);
            var eventId = Guid.NewGuid();
            var archive = Path.Combine(Path.GetTempPath(), "DComEasy-validation", "report-count-archive");
            typeof(MonitoringPage).GetMethod("SetHistory", PrivateInstance)!.Invoke(page,
                [new MonitoringEventIndexEntry[]
                {
                    new(eventId, second.TaskId, MonitoringEventState.Completed,
                        PdfPath: Path.Combine(archive, "2026-10-10_10-00-00", "监测报告.pdf"), GeneratedAtUtc: DateTimeOffset.UtcNow),
                    new(Guid.NewGuid(), definition.TaskId, MonitoringEventState.Failed)
                }]);
            var reportCell = page.TaskGrid.GetCellDisplayRectangle(page.TaskGrid.Columns["Reports"]!.Index, 1, false);
            page.TaskGrid.FirstDisplayedScrollingColumnIndex = page.TaskGrid.Columns["Reports"]!.Index;
            reportCell = page.TaskGrid.GetCellDisplayRectangle(page.TaskGrid.Columns["Reports"]!.Index, 1, false);
            var reportCenter = new Point(reportCell.Left + reportCell.Width / 2, reportCell.Top + reportCell.Height / 2);
            SendMonitoringMouse(0x0201, new IntPtr(1), reportCenter);
            SendMonitoringMouse(0x0202, IntPtr.Zero, reportCenter);
            Check(folders.SequenceEqual(new[] { archive }),
                "clicking the completed report count must open that task's actual archive directory, not the configured or event directory");
            Check(Convert.ToInt32(page.TaskGrid.Rows[0].Cells["Reports"].Value) == 0,
                "failed reports must not count as generated reports");
            var emptyReportCell = page.TaskGrid.GetCellDisplayRectangle(page.TaskGrid.Columns["Reports"]!.Index, 0, false);
            var emptyCenter = new Point(emptyReportCell.Left + emptyReportCell.Width / 2, emptyReportCell.Top + emptyReportCell.Height / 2);
            SendMonitoringMouse(0x0201, new IntPtr(1), emptyCenter);
            SendMonitoringMouse(0x0202, IntPtr.Zero, emptyCenter);
            Check(folders.Count == 1, "zero report counts must not open any directory");
            var otherArchive = Path.Combine(Path.GetTempPath(), "DComEasy-validation", "renamed-archive");
            typeof(MonitoringPage).GetMethod("SetHistory", PrivateInstance)!.Invoke(page,
                [new MonitoringEventIndexEntry[]
                {
                    new(eventId, second.TaskId, MonitoringEventState.Completed, EventDirectory: Path.Combine(archive, "event")),
                    new(Guid.NewGuid(), second.TaskId, MonitoringEventState.Completed, EventDirectory: Path.Combine(otherArchive, "event")),
                    new(Guid.NewGuid(), second.TaskId, MonitoringEventState.Failed)
                }]);
            SendMonitoringMouse(0x0201, new IntPtr(1), reportCenter);
            SendMonitoringMouse(0x0202, IntPtr.Zero, reportCenter);
            var folderMenu = Field<ContextMenuStrip>(page, "_reportFolders");
            Check(folderMenu.Items.OfType<ToolStripMenuItem>().Select(item => item.Text).Take(2)
                    .SequenceEqual(new[] { archive, otherArchive }),
                "reports saved under different names/output roots must expose all actual archive directories for selection");
            ((ToolStripMenuItem)folderMenu.Items[1]).PerformClick(); folderMenu.Close();
            Check(folders.SequenceEqual(new[] { archive, otherArchive }), "selecting a report archive must request that exact directory");
            Guid? retryId = null;
            var failed = Guid.NewGuid();
            typeof(MonitoringPage).GetProperty("RetryRequested", PrivateInstance)!.SetValue(page,
                new Func<Guid, bool>(id => { retryId = id; return true; }));
            typeof(MonitoringPage).GetMethod("SetHistory", PrivateInstance)!.Invoke(page,
                [new MonitoringEventIndexEntry[] { new(failed, second.TaskId, MonitoringEventState.Failed,
                    LastError: "PDF 保存失败：拒绝访问 D:\\Reports\\监测报告.pdf") }]);
            string Error(Guid id) => (string)typeof(MonitoringPage).GetMethod("TaskError", PrivateInstance)!.Invoke(page,
                [id, id == second.TaskId ? state with { TaskId = second.TaskId } : null])!;
            Check(Error(second.TaskId).Contains("PDF 保存失败：拒绝访问 D:\\Reports\\监测报告.pdf"),
                "failed report details must remain fully visible and copyable after removing the history-window action");
            Check(Error(second.TaskId).Contains(state.Error!) && !Error(definition.TaskId).Contains("PDF 保存失败"),
                "report diagnostics must preserve runtime errors and never leak into another task");
            page.TaskGrid.CurrentCell = page.TaskGrid.Rows[1].Cells["Name"];
            var copyError = page.TaskGrid.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item => item.Name == "CopyMonitoringError");
            copyError.PerformClick();
            Check(Clipboard.GetText().Contains("PDF 保存失败：拒绝访问 D:\\Reports\\监测报告.pdf"),
                "removing the error column must retain full report diagnostic copying in the context menu");
            var retry = page.TaskGrid.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(item => item.Name == "RetryMonitoringReports");
            retry.PerformClick();
            Check(retryId == failed, "removing Events/reports must retain an accessible retry action for failed snapshots/reports");
            typeof(MonitoringPage).GetProperty("RetryRequested", PrivateInstance)!.SetValue(page,
                new Func<Guid, bool>(_ => false));
            retry.PerformClick();
            Check(Error(second.TaskId).Contains("Already processing or the queue is full"),
                "a rejected report retry must provide copyable feedback rather than silently doing nothing");
            typeof(MonitoringPage).GetProperty("RetryRequested", PrivateInstance)!.SetValue(page,
                new Func<Guid, bool>(_ => true));
            retry.PerformClick();
            Check(!Error(second.TaskId).Contains("Already processing or the queue is full"),
                "an accepted retry must clear previous rejection feedback without hiding the retained report failure");
            page.TaskGrid.FirstDisplayedScrollingColumnIndex = 0;
        }
        var nameCell = page.TaskGrid.Rows[0].Cells["Name"];
        var nameBounds = page.TaskGrid.GetCellDisplayRectangle(nameCell.ColumnIndex, 0, true);
        var point = new Point(nameBounds.Left + 10, nameBounds.Top + nameBounds.Height / 2);
        SendMonitoringMouse(0x0201, new IntPtr(1), point);
        SendMonitoringMouse(0x0202, IntPtr.Zero, point);
        typeof(DataGridView).GetMethod("OnKeyDown", PrivateInstance)!.Invoke(page.TaskGrid, [new KeyEventArgs(Keys.Control | Keys.A)]);
        Check(page.TaskGrid.GetClipboardContent()?.GetText(TextDataFormat.UnicodeText) == definition.Name,
            "making row actions clickable must retain selectable, copyable text in ordinary task cells");

        void ClickAction(int row, int action)
        {
            var cell = page.TaskGrid.GetCellDisplayRectangle(page.TaskGrid.Columns["Actions"]!.Index, row, false);
            var rectangles = (Rectangle[])typeof(MonitoringPage).GetMethod("ActionBounds", PrivateInstance)!.Invoke(page, [cell])!;
            var bounds = rectangles[action];
            var center = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
            SendMonitoringMouse(0x0201, new IntPtr(1), center);
            SendMonitoringMouse(0x0202, IntPtr.Zero, center);
            Application.DoEvents();
        }
        void SendMonitoringMouse(uint message, IntPtr buttons, Point point) =>
            MonitoringSendMessage(page.TaskGrid.Handle, message, buttons, new IntPtr((point.Y << 16) | (point.X & 0xffff)));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr MonitoringSendMessage(IntPtr window, uint message, IntPtr wparam, IntPtr lparam);
}
