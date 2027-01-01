using static DComEasy.Core.Common.BackendText;
using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using DComEasy.Core.Common;
using DComEasy.Core.Connections;

namespace DComEasy.Windows.Connections;

internal sealed record ProbeHandshake(string Nonce, string Sid);

internal static class ProbePipeProtocol
{
    private const int MaximumMessageBytes = 64 * 1024;
    internal const int MaximumNodeMessageBytes = 8 * 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal static NamedPipeServerStream CreateServer(
        string pipeName,
        SidValue childSid)
    {
        var identity = WindowsIdentity.GetCurrent();
        var parentSid = identity.User
            ?? throw TextException<InvalidOperationException>(B("Probe.AdminSid"));
        var security = new PipeSecurity();
        foreach (var sid in new[]
                 {
                     parentSid,
                     new SecurityIdentifier(childSid.Value),
                     new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null)
                 }.Distinct())
        {
            security.AddAccessRule(new PipeAccessRule(
                sid,
                PipeAccessRights.ReadWrite,
                AccessControlType.Allow));
        }

        return NamedPipeServerStreamAcl.Create(
            pipeName,
            PipeDirection.InOut,
            maxNumberOfServerInstances: 1,
            PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous,
            inBufferSize: MaximumMessageBytes,
            outBufferSize: MaximumMessageBytes,
            security);
    }

    internal static async Task WriteAsync<T>(
        Stream stream,
        T message,
        CancellationToken cancellationToken, int maximumBytes = MaximumMessageBytes)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
        if (payload.Length > maximumBytes)
        {
            throw TextException<InvalidDataException>(B("Probe.MessageLarge"));
        }

        var length = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length, payload.Length);
        await stream.WriteAsync(length, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    internal static async Task<T> ReadAsync<T>(
        Stream stream,
        CancellationToken cancellationToken, int maximumBytes = MaximumMessageBytes)
    {
        var lengthBytes = new byte[4];
        await stream.ReadExactlyAsync(lengthBytes, cancellationToken).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(lengthBytes);
        if (length <= 0 || length > maximumBytes)
        {
            throw TextException<InvalidDataException>(B("Probe.MessageLength"));
        }

        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<T>(payload, JsonOptions)
            ?? throw TextException<InvalidDataException>(B("Probe.MessageJson"));
    }
}
