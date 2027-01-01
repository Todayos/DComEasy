using System.Globalization;
using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Environment;
using DComEasy.Core.Dcom;
using DComEasy.Core.Monitoring;
using DComEasy.App.Monitoring;

internal static partial class Program
{
    private static void CaptureReleaseScreenshots(string directory, string language)
    {
        if (!UseIsolatedSidebarDesktop()) throw new InvalidOperationException("An isolated desktop is required.");
        Directory.CreateDirectory(directory);
        var captureStartedUtc = DateTime.UtcNow;
        var stateDirectory = Path.Combine(Path.GetTempPath(), "DComEasy.ReleaseScreenshots", language);
        Directory.CreateDirectory(stateDirectory);
        var monitoringOnly = Environment.GetEnvironmentVariable("DCOMEASY_CAPTURE_MONITORING_ONLY") == "1";
        using var form = new MainForm(new NodeCoordinator(), new NodeProbe { ReadQuality = 0xC0 }, new Inspector(), new NodeCredentialStore(),
            languagePreferencePath: Path.Combine(stateDirectory, "language.json"),
            connectionHistoryDirectory: Path.Combine(stateDirectory, "history"),
            initialUiCulture: CultureInfo.GetCultureInfo(language));
        form.Size = monitoringOnly ? new Size(1760, 990) : new Size(1720, 1040);
        form.Show();
        Application.DoEvents();
        var items = new List<InspectionItem>
        {
            new("OPCEnum", BackendText.B("Opc.Version"), "3.1.4.132", InspectionStatus.Passed, BackendText.B("Opc.VersionReady"))
                { RequiredValueText = BackendText.B("Opc.VersionRequirement") },
            new("OPCEnum", BackendText.B("Opc.Registration"), @"SysWOW64\OpcEnum.exe", InspectionStatus.Passed, BackendText.B("Opc.RegistrationReady"))
                { RequiredValueText = BackendText.B("Opc.RegistrationRequirement") },
            new("OPCEnum", BackendText.B("Opc.Service"), BackendText.B("State.InstalledStopped"), InspectionStatus.Warning, BackendText.B("Opc.StartRecommended"))
                { RequiredValueText = BackendText.B("Opc.ServiceRequirement") }
        };
        foreach (var name in new[] { "gbda_aut.dll", "OPCDAAuto.dll" })
            items.Add(new InspectionItem("OPC DLL", name, BackendText.B("Dll.Ready"), InspectionStatus.Passed, BackendText.B("Dll.ReadyAdvice"))
                { RequiredValueText = BackendText.B("Dll.Requirement") });
        items.Insert(0, new InspectionItem("DCOM", BackendText.B("Dcom.Authentication"), BackendText.B("Authentication.Connect"),
            InspectionStatus.Information, null) { RequiredValueText = BackendText.B("Dcom.AuthenticationRequirement") });
        var permissions = (from area in new[] { DcomPermissionArea.Access, DcomPermissionArea.LaunchAndActivation }
            from scope in new[] { DcomPermissionScope.Restriction, DcomPermissionScope.Default }
            from principal in new[] { ("Administrators", "S-1-5-32-544"), ("SYSTEM", "S-1-5-18") }
            let rights = area == DcomPermissionArea.Access ? DcomRights.ExecuteLocal | DcomRights.ExecuteRemote
                : DcomRights.ExecuteLocal | DcomRights.ExecuteRemote | DcomRights.ActivateLocal | DcomRights.ActivateRemote
            select new DcomRolePermissionState(area, scope, principal.Item1, SidValue.Parse(principal.Item2),
                DcomPermissionOrigin.Explicit, rights, rights, rights, DcomPermissionApplicationState.Configured)).ToArray();
        form.ShowInspection(Snapshot() with { Items = items, DcomRolePermissions = permissions, DcomConfigurationPermissions = permissions });
        if (monitoringOnly)
        {
            Field<Button>(form, "InspectionNavigationButton").PerformClick();
            Capture("demo-diagnosis");
            Field<Button>(form, "ConfigurationNavigationButton").PerformClick();
            Capture("demo-configuration");
            Field<Button>(form, "ConnectionNavigationButton").PerformClick();
            Field<TextBox>(form, "HostTextBox").Text = "demo-server";
            Field<Control>(form, "ProgIdTextBox").Text = "Demo.OPCServer";
            Field<Button>(form, "TestConnectionButton").PerformClick();
            Wait();
            Check(Field<TreeView>(form, "OpcNodesTree").Nodes.Count == 1,
                "release connection demo must show the connected sample server");
            Capture("demo-connection");
        }
        else
        {
        Field<Button>(form, "InspectionNavigationButton").PerformClick();
        Capture("diagnosis");
        Field<Button>(form, "ConfigurationNavigationButton").PerformClick();
        Wait();
        Capture("configuration");
        Field<Button>(form, "ConfigurationTemplateButton").PerformClick();
        Capture("templates");
        Field<Button>(form, "ConnectionNavigationButton").PerformClick();
        Field<TextBox>(form, "HostTextBox").Text = "demo-server";
        Field<Control>(form, "ProgIdTextBox").Text = "Demo.OPCServer";
        Field<Button>(form, "TestConnectionButton").PerformClick();
        Wait();
        var tree = Field<TreeView>(form, "OpcNodesTree");
        Check(tree.Nodes.Count == 1, "release screenshot must show the connected demo tree");
        tree.Nodes[0].Expand();
        Wait();
        Capture("connection");
        var grid = Field<DataGridView>(form, "OpcValueGrid");
        foreach (TreeNode node in tree.Nodes[0].Nodes)
        {
            tree.SelectedNode = node;
            tree.ContextMenuStrip!.Items.Find("AddMonitor", false).Single().PerformClick();
        }
        grid.CurrentCell = grid.Rows[0].Cells["ItemId"];
        grid.ContextMenuStrip!.Items.Find("ReadMonitorOnce", false).Single().PerformClick();
        Wait();
        Capture("single-read");
        foreach (DataGridViewRow row in grid.Rows) row.Cells["MonitorSelected"].Value = true;
        grid.ContextMenuStrip.Items.Find("ReadMonitorOnce", false).Single().PerformClick();
        Wait();
        ((ToolStripMenuItem)grid.ContextMenuStrip.Items.Find("OpcRefreshInterval", false).Single())
            .DropDownItems.Find("Interval5", false).Single().PerformClick();
        Application.DoEvents();
        Check(grid.Rows.Cast<DataGridViewRow>().All(row => row.Cells["Interval"].Value?.ToString()?.Contains('5') == true),
            "release screenshot must show five-second polling on both points");
        Capture("batch-refresh-5s");
        }
        var taskId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var startedAt = new DateTimeOffset(captureStartedUtc);
        var points = new[]
        {
            new MonitoringPoint("Temperature", "Demo.Channel1.Temperature"),
            new MonitoringPoint("Pressure", "Demo.Channel1.Pressure"),
            new MonitoringPoint("Flow Rate", "Demo.Channel1.FlowRate")
        };
        var server = new MonitoringServer("demo-server", 135, "Demo.OPCServer", null);
        var task = new MonitoringTaskDraft(taskId,
            language == "zh-CN" ? "多点趋势监测" : "Multi-point Monitoring", points, 1,
            new MonitoringTriggerDraft(true, points[0].ItemId, NumericComparison.LessThan, 23.7),
            30, 30, "DemoReports", startedAt.AddMinutes(-3), server);
        var batches = Enumerable.Range(0, 40).Select(round =>
        {
            var at = startedAt.AddSeconds(round);
            var values = new[]
            {
                24.2 + Math.Sin(round / 5.0) * 0.8,
                22.4 + Math.Sin(round / 7.0) * 0.5,
                26.1 + Math.Cos(round / 6.0) * 0.6
            };
            var samples = points.Select((point, index) => new MonitoringSample(round + 1, at, at,
                point.ItemId, values[index].ToString("0.00", CultureInfo.InvariantCulture), "Double",
                values[index], 0xC0, at, null)).ToArray();
            return new MonitoringBatch(taskId, runId, round + 1, at, at, samples);
        }).ToArray();
        var state = new MonitoringRunState(taskId, runId, MonitoringCollectionState.Collecting,
            MonitoringDetectionState.Detecting, startedAt, batches[^1].SampledAtUtc, null, null)
        { TaskStartedAtUtc = startedAt };
        var monitoringPage = Field<MonitoringPage>(form, "_monitoringPage");
        monitoringPage.RefreshData([task], [state]);
        monitoringPage.SetBatches(taskId, batches);
        Check(monitoringPage.TaskGrid.Rows.Count == 1
              && Convert.ToString(monitoringPage.TaskGrid.Rows[0].Cells["PointCount"].Value) == "3",
            "release task screenshot must show the three synthetic demo tags");
        Field<Button>(form, "MonitoringNavigationButton").PerformClick();
        Capture(monitoringOnly ? "demo-monitoring-tasks" : "monitoring-tasks");
        var trendType = typeof(MonitoringPage).Assembly.GetType("DComEasy.App.Monitoring.MonitoringTrendWindow")!;
        Func<Guid, Task<IReadOnlyList<MonitoringBatch>>> readTrend =
            _ => Task.FromResult<IReadOnlyList<MonitoringBatch>>(batches);
        using (var trend = (Form)Activator.CreateInstance(trendType, PrivateInstance, null,
            [task, readTrend, batches, null], null)!)
        {
            trend.Size = form.Size;
            trend.Show(form);
            Application.DoEvents();
            Field<System.Windows.Forms.Timer>(trend, "_timer").Stop();
            Check(Field<MonitoringTrendControl>(trend, "_chart").Series.Count == 3,
                "release trend screenshot must draw all three demo series");
            CaptureControl(trend, monitoringOnly ? "demo-monitoring-trend" : "monitoring-trend");
            if (!monitoringOnly)
            {
                var setData = trendType.GetMethod("SetData", PrivateInstance)!;
                for (var count = 20; count <= batches.Length; count++)
                {
                    setData.Invoke(trend, [task, batches[..count]]);
                    CaptureControl(trend, $"trend-{count}");
                }
                Descendants(trend).OfType<TabControl>().Single().SelectedIndex = 1;
                CaptureControl(trend, "samples");
            }
            trend.Close();
        }
        var triggerBatch = batches[20];
        var rule = new NumericTriggerRule(points[0].ItemId, NumericComparison.LessThan, 23.7);
        Check(triggerBatch.Samples[0].NumericValue < rule.Threshold,
            "release report sample must actually satisfy its trigger rule");
        var seed = new MonitoringEventSeed(Guid.NewGuid(), runId, triggerBatch.SampledAtUtc,
            triggerBatch.SampledAtUtc.AddSeconds(-30), batches[0].SampledAtUtc,
            triggerBatch.SampledAtUtc.AddSeconds(30), rule, triggerBatch.Samples[0]);
        var report = new MonitoringEventSnapshot(seed.EventId, taskId, runId, task.Name, server,
            points, 1, startedAt, seed, batches[0].SampledAtUtc, batches[^1].SampledAtUtc,
            true, true, batches, task.OutputDirectory);
        File.WriteAllBytes(Path.Combine(directory, "monitoring-report-" + language + ".pdf"),
            MonitoringPdfReport.Render(report, CultureInfo.GetCultureInfo(language)));
        if (monitoringOnly)
        {
            foreach (var scene in new[] { "demo-diagnosis", "demo-configuration", "demo-connection", "demo-monitoring-tasks", "demo-monitoring-trend" })
            {
                var path = Path.Combine(directory, scene + "-" + language + ".png");
                Check(File.Exists(path) && File.GetLastWriteTimeUtc(path) >= captureStartedUtc,
                    "release demo must capture a fresh current-UI scene: " + scene);
            }
        }
        form.Close();

        void Wait() => PumpUntil(() => !Field<bool>(form, "_isBusy") && !Field<bool>(form, "_opcWorkBusy"), "screenshot operation must finish");
        void Capture(string name) => CaptureControl(form, name);
        void CaptureControl(Control control, string name)
        {
            Application.DoEvents();
            control.Refresh();
            using var bitmap = new Bitmap(control.Width, control.Height);
            control.DrawToBitmap(bitmap, new Rectangle(Point.Empty, control.Size));
            bitmap.Save(Path.Combine(directory, name + "-" + language + ".png"));
        }
    }
}
