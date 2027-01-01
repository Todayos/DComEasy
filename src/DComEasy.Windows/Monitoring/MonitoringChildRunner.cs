using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using DComEasy.Windows.Connections;

namespace DComEasy.Windows.Monitoring;

public static class MonitoringChildRunner
{
    public static int Run(ProbeChildOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        object? server = null;
        OpcMonitoringSession? session = null;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var actualSid = identity.User?.Value;
            if (actualSid is null || !string.Equals(actualSid, options.ExpectedSid.Value, StringComparison.Ordinal)) return 3;
            using var pipe = new NamedPipeClientStream(".", options.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(10_000);
            ProbePipeProtocol.WriteAsync(pipe, new ProbeHandshake(options.Nonce, actualSid), default)
                .GetAwaiter().GetResult();
            var initialization = MonitoringPipeProtocol.ReadAsync<MonitoringInitialization>(pipe, default)
                .GetAwaiter().GetResult();
            try
            {
                var definition = initialization.Definition;
                var clsid = definition.Server.Clsid
                    ?? OpcServerResolver.Resolve(definition.Server.Host, definition.Server.ProgId);
                var remoteType = Type.GetTypeFromCLSID(clsid, definition.Server.Host, throwOnError: true)!;
                server = Activator.CreateInstance(remoteType)
                    ?? throw new COMException("OPC server activation returned no instance.");
                session = OpcMonitoringSession.Create(server, definition);
                MonitoringPipeProtocol.WriteAsync(pipe, new MonitoringPipeResponse(true), default)
                    .GetAwaiter().GetResult();
            }
            catch (Exception exception)
            {
                MonitoringPipeProtocol.WriteAsync(pipe,
                    new MonitoringPipeResponse(false, Error: exception.ToString()), default).GetAwaiter().GetResult();
                return 1;
            }

            while (true)
            {
                var command = MonitoringPipeProtocol.ReadAsync<MonitoringPipeCommand>(pipe, default)
                    .GetAwaiter().GetResult();
                if (command.Kind == MonitoringCommandKind.Stop)
                {
                    session.DisposeAsync().AsTask().GetAwaiter().GetResult();
                    session = null;
                    MonitoringPipeProtocol.WriteAsync(pipe, new MonitoringPipeResponse(true), default)
                        .GetAwaiter().GetResult();
                    return 0;
                }
                try
                {
                    var batch = session.ReadAsync(command.RoundId, command.RoundStartedAtUtc, default)
                        .GetAwaiter().GetResult();
                    MonitoringPipeProtocol.WriteAsync(pipe, new MonitoringPipeResponse(true, batch), default)
                        .GetAwaiter().GetResult();
                }
                catch (Exception exception)
                {
                    MonitoringPipeProtocol.WriteAsync(pipe,
                        new MonitoringPipeResponse(false, Error: exception.ToString()), default).GetAwaiter().GetResult();
                }
            }
        }
        catch
        {
            return 2;
        }
        finally
        {
            if (session is not null) session.DisposeAsync().AsTask().GetAwaiter().GetResult();
            if (server is not null && Marshal.IsComObject(server)) Marshal.FinalReleaseComObject(server);
        }
    }
}
