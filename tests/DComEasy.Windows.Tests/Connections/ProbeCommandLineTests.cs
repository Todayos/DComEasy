using DComEasy.Windows.Connections;

namespace DComEasy.Windows.Tests.Connections;

public sealed class ProbeCommandLineTests
{
    [Fact]
    public void Child_arguments_contain_pipe_nonce_and_sid_but_not_password()
    {
        var args = ProbeCommandLine.Build(
            "pipe-1",
            "nonce-1",
            "S-1-5-21-1");
        var command = string.Join(' ', args);

        Assert.Contains("pipe-1", command);
        Assert.Contains("nonce-1", command);
        Assert.DoesNotContain("Password123!", command);
        Assert.DoesNotContain("--password", command, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Build_round_trips_through_parser()
    {
        var args = ProbeCommandLine.Build(
            "pipe name",
            "nonce",
            "S-1-5-21-1").ToArray();

        Assert.True(ProbeCommandLine.TryParse(args, out var options));
        Assert.Equal("pipe name", options!.PipeName);
        Assert.Equal("nonce", options.Nonce);
        Assert.Equal("S-1-5-21-1", options.ExpectedSid.Value);
        Assert.Equal(ProbeOperationKind.Connection, options.Operation);
    }

    [Fact]
    public void Discovery_arguments_round_trip_with_an_explicit_operation()
    {
        var args = ProbeCommandLine.Build("pipe", "nonce", "S-1-5-21-1",
            ProbeOperationKind.Discovery);
        Assert.True(ProbeCommandLine.TryParse(args, out var options));
        Assert.Equal(ProbeOperationKind.Discovery, options!.Operation);
        Assert.Equal("--discover-opc", args[0]);
    }
}
