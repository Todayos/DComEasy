using DComEasy.Core.Monitoring;

namespace DComEasy.Core.Tests.Monitoring;

public sealed class MonitoringValidationTests
{
    [Fact]
    public void Trend_preview_requires_points_and_complete_current_connection_but_not_a_trigger()
    {
        var server = new MonitoringServer("opc-server", 135, "Vendor.Server", null);
        var draft = new MonitoringTaskDraft(Guid.NewGuid(), "趋势任务", [new("A", "A")], 1,
            null, 30, 30, "", DateTimeOffset.UtcNow, server);
        var method = typeof(MonitoringValidation).GetMethod("CheckTrendPreview");
        Assert.NotNull(method);
        string Check(MonitoringTaskDraft task, string host, string port, string progId, string clsid,
            string user, string password) => method!.Invoke(null, [task, host, port, progId, clsid, user, password])!.ToString()!;

        Assert.Equal("MissingPoints", Check(draft with { Points = [] }, "", "135", "", "", "", ""));
        Assert.Equal("MissingHost", Check(draft, "", "135", "Vendor.Server", "", "opc-user", "secret"));
        Assert.Equal("InvalidPort", Check(draft, "opc-server", "0", "Vendor.Server", "", "opc-user", "secret"));
        Assert.Equal("MissingServerId", Check(draft, "opc-server", "135", "", "", "opc-user", "secret"));
        Assert.Equal("InvalidClsid", Check(draft, "opc-server", "135", "", "not-a-guid", "opc-user", "secret"));
        Assert.Equal("MissingCredentials", Check(draft, "opc-server", "135", "Vendor.Server", "", "", ""));
        Assert.Equal("MissingCredentials", Check(draft, "opc-server", "135", "Vendor.Server", "", "opc-user", ""));
        Assert.Equal("ServerMismatch", Check(draft, "other-server", "135", "Vendor.Server", "", "opc-user", "secret"));
        Assert.Equal("None", Check(draft, "opc-server", "135", "Vendor.Server", "", "opc-user", "secret"));
    }

    [Fact]
    public void Empty_draft_can_be_saved_without_server_points_or_report_directory()
    {
        var draft = new MonitoringTaskDraft(Guid.NewGuid(), "空任务", [], 1, null, 60, 60, "", DateTimeOffset.UtcNow);
        MonitoringValidation.ValidateDraft(draft, []);
        Assert.Empty(draft.Points);
        Assert.Null(draft.PointSourceServer);
    }

    [Fact]
    public void Incomplete_rule_is_persisted_but_cannot_execute()
    {
        var draft = new MonitoringTaskDraft(Guid.NewGuid(), "任务", [new("A", "A")], 1,
            new(true, "A", NumericComparison.LessThan, null), 60, 60, "", DateTimeOffset.UtcNow);
        MonitoringValidation.ValidateDraft(draft, []);
        var error = Assert.Throws<ArgumentException>(() => MonitoringValidation.Resolve(draft,
            new(new("server", 135, "Vendor.Server", null), new("opc-user", "secret"), DComEasy.Core.Common.SidValue.Parse("S-1-5-21-1"))));
        Assert.Equal("Trigger", error.ParamName);
    }

    [Fact]
    public void Point_source_mismatch_is_rejected_before_execution()
    {
        var draft = MonitoringTaskDraft.FromDefinition(Definition()) with { Trigger = null };
        var error = Assert.Throws<ArgumentException>(() => MonitoringValidation.Resolve(draft,
            new(new("other", 135, "Vendor.Server", null), new("opc-user", "secret"), DComEasy.Core.Common.SidValue.Parse("S-1-5-21-1"))));
        Assert.Equal("PointSourceServer", error.ParamName);
    }

    [Fact]
    public void Valid_definition_preserves_stable_identity_and_normalizes_server_text()
    {
        var id = Guid.NewGuid();
        var definition = Definition(id: id, server: new MonitoringServer("  OPC-SERVER  ", 135, "  Vendor.Server.1  ", null));

        MonitoringValidation.Validate(definition, []);

        Assert.Equal(id, definition.TaskId);
        Assert.Equal("OPC-SERVER", definition.Server.Host);
        Assert.Equal("Vendor.Server.1", definition.Server.ProgId);
    }

    [Fact]
    public void Names_must_be_unique_ignoring_case_and_surrounding_space()
    {
        var existing = Definition(name: "压力监测");
        var duplicate = Definition(name: "  压力监测  ");

        var error = Assert.Throws<ArgumentException>(() =>
            MonitoringValidation.Validate(duplicate, [existing]));

        Assert.Equal("Name", error.ParamName);
    }

    [Fact]
    public void Editing_the_same_task_does_not_conflict_with_its_own_name()
    {
        var id = Guid.NewGuid();
        var definition = Definition(id: id, name: "任务");

        MonitoringValidation.Validate(definition, [definition with { SamplingIntervalSeconds = 2 }]);
    }

    [Fact]
    public void Task_identity_must_not_be_empty()
    {
        var error = Assert.Throws<ArgumentException>(() =>
            MonitoringValidation.Validate(Definition(id: Guid.Empty), []));
        Assert.Equal("TaskId", error.ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65)]
    public void Point_count_must_be_between_one_and_sixty_four(int count)
    {
        var definition = Definition(points: Enumerable.Range(0, count)
            .Select(index => new MonitoringPoint($"P{index}", $"item-{index}"))
            .ToArray());

        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            MonitoringValidation.Validate(definition, []));

        Assert.Equal("Points", error.ParamName);
    }

    [Fact]
    public void Item_ids_are_deduplicated_with_ordinal_case_sensitive_identity()
    {
        MonitoringValidation.Validate(Definition(points:
        [
            new MonitoringPoint("Upper", "Area.Value"),
            new MonitoringPoint("Lower", "area.value")
        ], rule: new NumericTriggerRule("Area.Value", NumericComparison.LessThan, 1)), []);

        var duplicate = Definition(points:
        [
            new MonitoringPoint("First", "Area.Value"),
            new MonitoringPoint("Second", "Area.Value")
        ], rule: new NumericTriggerRule("Area.Value", NumericComparison.LessThan, 1));
        var error = Assert.Throws<ArgumentException>(() =>
            MonitoringValidation.Validate(duplicate, []));
        Assert.Equal("Points", error.ParamName);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3600)]
    public void Sampling_interval_accepts_documented_boundaries(int seconds) =>
        MonitoringValidation.Validate(Definition(interval: seconds), []);

    [Theory]
    [InlineData(0)]
    [InlineData(3601)]
    public void Sampling_interval_rejects_values_outside_documented_boundaries(int seconds)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            MonitoringValidation.Validate(Definition(interval: seconds), []));
        Assert.Equal("SamplingIntervalSeconds", error.ParamName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    public void Event_windows_accept_documented_boundaries(int seconds) =>
        MonitoringValidation.Validate(Definition(before: seconds, after: seconds), []);

    [Theory]
    [InlineData(-1)]
    [InlineData(61)]
    [InlineData(3601)]
    public void Event_windows_reject_values_outside_documented_boundaries(int seconds)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            MonitoringValidation.Validate(Definition(before: seconds), []));
        Assert.Equal("PreTriggerSeconds", error.ParamName);
        Assert.Equal("PostTriggerSeconds", Assert.Throws<ArgumentOutOfRangeException>(() =>
            MonitoringValidation.Validate(Definition(after: seconds), [])).ParamName);
        Assert.Equal("PreTriggerSeconds", Assert.Throws<ArgumentOutOfRangeException>(() =>
            MonitoringValidation.ValidateDraft(MonitoringTaskDraft.FromDefinition(Definition(before: seconds)), [])).ParamName);
        Assert.Equal("PostTriggerSeconds", Assert.Throws<ArgumentOutOfRangeException>(() =>
            MonitoringValidation.ValidateDraft(MonitoringTaskDraft.FromDefinition(Definition(after: seconds)), [])).ParamName);
    }

    [Fact]
    public void Trigger_point_must_belong_to_the_task()
    {
        var error = Assert.Throws<ArgumentException>(() => MonitoringValidation.Validate(
            Definition(rule: new NumericTriggerRule("missing", NumericComparison.LessThan, 1)), []));

        Assert.Equal("TriggerRule", error.ParamName);
    }

    [Fact]
    public void Trigger_configuration_requires_an_output_directory()
    {
        var error = Assert.Throws<ArgumentException>(() => MonitoringValidation.Validate(
            Definition(outputDirectory: ""), []));

        Assert.Equal("OutputDirectory", error.ParamName);
    }

    [Theory]
    [InlineData(NumericComparison.LessThan)]
    [InlineData(NumericComparison.LessThanOrEqual)]
    [InlineData(NumericComparison.GreaterThan)]
    [InlineData(NumericComparison.GreaterThanOrEqual)]
    public void All_documented_comparisons_are_valid(NumericComparison comparison) =>
        MonitoringValidation.Validate(Definition(rule: new NumericTriggerRule("A", comparison, 1)), []);

    [Fact]
    public void Undefined_comparison_is_rejected()
    {
        var error = Assert.Throws<ArgumentException>(() => MonitoringValidation.Validate(
            Definition(rule: new NumericTriggerRule("A", (NumericComparison)99, 1)), []));
        Assert.Equal("TriggerRule", error.ParamName);
    }

    [Fact]
    public void Samples_are_usable_only_for_finite_numeric_good_quality_results()
    {
        var now = DateTimeOffset.UtcNow;
        MonitoringSample Sample(double? value, int quality = 0xC0, string? error = null) =>
            new(1, now, now, "A", value?.ToString() ?? "text", "VT_R8", value, quality, now, error);

        Assert.True(Sample(1.25).IsUsable);
        Assert.False(Sample(1.25, 0x40).IsUsable);
        Assert.False(Sample(1.25, error: "read failed").IsUsable);
        Assert.False(Sample(null).IsUsable);
        Assert.False(Sample(double.NaN).IsUsable);
        Assert.False(Sample(double.PositiveInfinity).IsUsable);
    }

    private static MonitoringTaskDefinition Definition(
        Guid? id = null,
        string name = "任务一",
        MonitoringServer? server = null,
        IReadOnlyList<MonitoringPoint>? points = null,
        int interval = 1,
        NumericTriggerRule? rule = null,
        int before = 60,
        int after = 60,
        string outputDirectory = "D:\\Reports") => new(
            id ?? Guid.NewGuid(),
            name,
            server ?? new MonitoringServer("server", 135, "Vendor.Server", Guid.NewGuid()),
            points ?? [new MonitoringPoint("A", "A")],
            interval,
            rule ?? new NumericTriggerRule("A", NumericComparison.LessThan, 1),
            before,
            after,
            outputDirectory,
            "opc-user",
            DateTimeOffset.UtcNow);
}
