using System.Runtime.InteropServices;
using DComEasy.Core.Connections;
using DComEasy.Windows.Connections;

namespace DComEasy.Windows.Tests.Connections;

public sealed class OpcNodeReaderTests
{
    [Fact]
    public void Default_browse_returns_only_root_children_without_descending_or_reading()
    {
        var access = new FakeAccess();
        var result = OpcNodeReader.Run(() => access, Request(), default);
        Assert.Null(result.Error);
        Assert.False(result.Truncated);
        Assert.Equal(2, result.Nodes.Count);
        Assert.Null(result.Nodes[0].ParentId);
        Assert.Null(result.Nodes[0].ItemId);
        Assert.Equal(["machine"], result.Nodes[0].BrowsePath);
        Assert.Equal("opaque::root", result.Nodes[1].ItemId);
        Assert.Equal(0, access.Reads);
        Assert.True(access.Disposed);
        Assert.False(access.InBranch);
    }

    [Fact]
    public void Flat_namespace_does_not_request_branches()
    {
        var access = new FakeAccess { IsFlat = true };
        var result = OpcNodeReader.Run(() => access, Request(), default);
        Assert.Single(result.Nodes);
        Assert.Equal(0, access.BranchRequests);
    }

    [Fact]
    public void Expanding_a_branch_uses_the_exact_path_and_keeps_the_root_out_of_its_result()
    {
        var access = new FakeAccess();
        var result = OpcNodeReader.Run(() => access,
            Request().ForNodes(OpcNodeOperation.Browse, browsePath: ["machine"]), default);
        Assert.Null(result.Error);
        Assert.Equal("opaque::machine/tag.1", Assert.Single(result.Nodes).ItemId);
        Assert.True(access.Disposed);
    }

    [Fact]
    public void Branch_failure_is_reported_without_discarding_the_existing_parent_tree()
    {
        var access = new FakeAccess { FailBranch = true };
        var result = OpcNodeReader.Run(() => access,
            Request().ForNodes(OpcNodeOperation.Browse, browsePath: ["machine"]), default);
        Assert.NotNull(result.Error);
        Assert.Empty(result.Nodes);
        Assert.True(access.Disposed);
    }

    [Fact]
    public void Limits_return_explicit_partial_results()
    {
        var result = OpcNodeReader.Run(() => new FakeAccess(), Request(), default, maximumNodes: 1);
        Assert.True(result.Truncated);
        Assert.Single(result.Nodes);
    }

    [Fact]
    public void Cancellation_stops_before_connecting()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => OpcNodeReader.Run(
            () => throw new InvalidOperationException("must not connect"), Request(), cancel.Token));
    }

    [Fact]
    public void Read_is_explicit_and_does_not_browse_or_change_item_id()
    {
        var access = new FakeAccess();
        var result = OpcNodeReader.Run(() => access, Request().ForNodes(OpcNodeOperation.Read, "opaque::machine/tag.1"), default);
        Assert.Empty(result.Nodes);
        Assert.Equal("opaque::machine/tag.1", result.Value!.ItemId);
        Assert.Equal(0x40, result.Value.Quality);
        Assert.Equal(1, access.Reads);
        Assert.Equal(0, access.BranchRequests);
    }

    [Fact]
    public void Value_formatting_handles_arrays_nulls_and_large_strings()
    {
        Assert.Equal("0", OpcNodeReader.FormatValue(false));
        Assert.Equal("1", OpcNodeReader.FormatValue(true));
        Assert.Equal("[0, 1]", OpcNodeReader.FormatValue(new[] { false, true }));
        Assert.Equal("[1, 2, 3]", OpcNodeReader.FormatValue(new[] { 1, 2, 3 }));
        Assert.Equal("(null)", OpcNodeReader.FormatValue(null));
        Assert.EndsWith("…", OpcNodeReader.FormatValue(new string('x', 5000)));
    }

    [Theory]
    [InlineData((short)0, "0")]
    [InlineData((short)-1, "1")]
    public void Native_opc_boolean_variant_formats_as_zero_or_one(short nativeValue, string expected)
    {
        if (!OperatingSystem.IsWindows()) return;
        var state = Marshal.AllocCoTaskMem(32);
        try
        {
            Marshal.Copy(new byte[32], 0, state, 32);
            Marshal.WriteInt16(state, 16, 11); // VT_BOOL in OPCITEMSTATE's VARIANT.
            Marshal.WriteInt16(state, 24, nativeValue);
            var value = Marshal.GetObjectForNativeVariant(state + 16);
            Assert.IsType<bool>(value);
            Assert.Equal(expected, OpcNodeReader.FormatValue(value));
        }
        finally { Marshal.FreeCoTaskMem(state); }
    }

    [Fact]
    public async Task Large_node_lists_and_read_requests_survive_the_pipe()
    {
        var request = Request().ForNodes(OpcNodeOperation.Read, "opaque::machine/tag.1");
        var nodes = Enumerable.Range(0, 1000).Select(i => new OpcNode(i, null, "温度" + i, "机器.温度" + i)).ToArray();
        var result = ProbeErrorClassifier.Succeeded(TimeSpan.Zero) with { NodeResult = new(nodes) };
        using var stream = new MemoryStream();
        await ProbePipeProtocol.WriteAsync(stream, request, default);
        await ProbePipeProtocol.WriteAsync(stream, result, default, ProbePipeProtocol.MaximumNodeMessageBytes);
        Assert.True(stream.Length > 65536);
        stream.Position = 0;
        var receivedRequest = await ProbePipeProtocol.ReadAsync<ConnectionProbeRequest>(stream, default);
        Assert.Equal(OpcNodeOperation.Read, receivedRequest.NodeOperation);
        Assert.Equal(request.ItemId, receivedRequest.ItemId);
        var received = await ProbePipeProtocol.ReadAsync<ConnectionProbeResult>(stream, default, ProbePipeProtocol.MaximumNodeMessageBytes);
        Assert.Equal(nodes.Select(n => (n.Id, n.ParentId, n.Name, n.ItemId)),
            received.NodeResult!.Nodes.Select(n => (n.Id, n.ParentId, n.Name, n.ItemId)));
        Assert.All(received.NodeResult.Nodes, n => Assert.Empty(n.BrowsePath));
    }

    [Fact]
    public async Task Branch_paths_and_batch_item_ids_cross_the_pipe_without_splitting_names()
    {
        var request = Request().ForNodes(OpcNodeOperation.Browse, browsePath: ["目录.1", "a/b"]);
        using var stream = new MemoryStream();
        await ProbePipeProtocol.WriteAsync(stream, request, default);
        stream.Position = 0;
        var received = await ProbePipeProtocol.ReadAsync<ConnectionProbeRequest>(stream, default);
        Assert.Equal(request.BrowsePath, received.BrowsePath);
    }

    [Fact]
    public void Batch_read_keeps_successful_points_when_another_point_fails()
    {
        var access = new FakeAccess { FailReadId = "bad" };
        var result = OpcNodeReader.Run(() => access,
            Request().ForNodes(OpcNodeOperation.Read, itemIds: ["bad", "good", "good"]), default);
        Assert.Null(result.Error);
        Assert.Equal(2, result.ReadResults.Count);
        Assert.NotNull(result.ReadResults[0].Error);
        Assert.Null(result.ReadResults[0].Value);
        Assert.Equal("good", result.ReadResults[1].Value!.ItemId);
        Assert.Equal(2, access.Reads);
        Assert.Equal(0, access.BranchRequests);
    }

    private static ConnectionProbeRequest Request() => new("server", "Test.Server", nodeOperation: OpcNodeOperation.Browse);

    private sealed class FakeAccess : IOpcNodeAccess
    {
        public bool IsFlat { get; init; }
        public bool InBranch { get; private set; }
        public bool FailBranch { get; init; }
        public bool Disposed { get; private set; }
        public int Reads { get; private set; }
        public int BranchRequests { get; private set; }
        public string? FailReadId { get; init; }
        public IEnumerable<string> Names(bool branches)
        {
            if (branches) { BranchRequests++; return InBranch ? [] : ["machine"]; }
            if (InBranch && FailBranch) throw new COMException("browse denied", unchecked((int)0x80070005));
            return InBranch ? ["tag.1"] : ["root"];
        }
        public string ItemId(string name) => "opaque::" + (InBranch ? "machine/" : "") + name;
        public void Down(string name) => InBranch = true;
        public void Up() => InBranch = false;
        public OpcNodeValue Read(string itemId)
        {
            Reads++;
            if (itemId == FailReadId) throw new COMException("read denied");
            return new(itemId, "42", 0x40, DateTimeOffset.UnixEpoch);
        }
        public void Dispose() => Disposed = true;
    }
}
