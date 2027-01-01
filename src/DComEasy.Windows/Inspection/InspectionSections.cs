using DComEasy.Core.Localization;
using static DComEasy.Core.Common.BackendText;
using System.Collections;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.ServiceProcess;
using Microsoft.Win32;
using DComEasy.Core.Dcom;
using DComEasy.Core.Dlls;
using DComEasy.Core.Environment;
using DComEasy.Core.Users;

namespace DComEasy.Windows.Inspection;

internal sealed class SystemInspectionSection : IInspectionSection
{
    private static readonly string[] RequiredServices = ["RpcSs", "DcomLaunch", "RpcEptMapper"];
    public string Name => Legacy(NameText);
    public LocalizedText NameText => B("Category.System");

    public async Task<IReadOnlyList<InspectionItem>> InspectAsync(
        string? opcUserName,
        CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows()) throw TextException<PlatformNotSupportedException>(B("Platform.Windows"));
        cancellationToken.ThrowIfCancellationRequested();
        using var identity = WindowsIdentity.GetCurrent();
        object sid = (object?)identity.User?.Value ?? B("State.Unreadable");
        var isAdmin = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        var items = new List<InspectionItem>
        {
            Info(B("Category.System"), B("Inspection.Computer"), global::System.Environment.MachineName),
            Info(B("Category.System"), B("Inspection.WindowsVersion"), RuntimeInformation.OSDescription),
            Info(B("Category.System"), B("Inspection.OsArchitecture"), RuntimeInformation.OSArchitecture.ToString()),
            Info(B("Category.System"), B("Inspection.ProcessArchitecture"), RuntimeInformation.ProcessArchitecture.ToString()),
            Info(B("Category.Identity"), B("Inspection.LoginUser"), identity.Name ?? global::System.Environment.UserName),
            Info(B("Category.Identity"), B("Inspection.UserSid"), sid),
            Info(B("Category.Identity"), B("Inspection.AuthenticationType"), (object?)identity.AuthenticationType ?? B("State.Unknown")),
            new(B("Category.Identity"), B("Inspection.Elevation"), isAdmin ? B("State.Elevated") : B("State.NotElevated"),
                isAdmin ? InspectionStatus.Passed : InspectionStatus.Failed,
                isAdmin ? B("Inspection.AdminReady") : B("Inspection.AdminRequired"))
        };

        var addresses = await Dns.GetHostAddressesAsync(global::System.Environment.MachineName, cancellationToken)
            .ConfigureAwait(false);
        items.Add(Info(B("Category.Network"), B("Inspection.LocalIp"), addresses.Length == 0
            ? B("State.NoAddress")
            : string.Join(", ", addresses.Select(address => address.ToString()))));

        foreach (var serviceName in RequiredServices)
        {
            try
            {
                using var service = new ServiceController(serviceName);
                var running = service.Status == ServiceControllerStatus.Running;
                items.Add(new InspectionItem(
                    B("Category.Service"),
                    serviceName,
                    B("Service." + service.Status),
                    running ? InspectionStatus.Passed : InspectionStatus.Failed,
                    running ? B("Inspection.ServiceRunning") : B("Inspection.ServiceStopped")));
            }
            catch (InvalidOperationException exception)
            {
                items.Add(new InspectionItem(B("Category.Service"), serviceName, B("State.Unavailable"),
                    InspectionStatus.Failed, FromException(exception)));
            }
        }

        return items;
    }

    private static InspectionItem Info(object category, object name, object value) =>
        new(category, name, value, InspectionStatus.Information, null);
}

internal sealed class PortInspectionSection : IInspectionSection
{
    public string Name => Legacy(NameText);
    public LocalizedText NameText => B("Category.Port");

    public Task<IReadOnlyList<InspectionItem>> InspectAsync(
        string? opcUserName,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var listeners = IPGlobalProperties.GetIPGlobalProperties()
            .GetActiveTcpListeners()
            .Where(endpoint => endpoint.Port == 135)
            .ToArray();
        var items = new List<InspectionItem>
        {
            new(
                B("Category.Port"),
                "RPC Endpoint Mapper / TCP 135",
                listeners.Length == 0
                    ? B("State.NotListening")
                    : string.Join(", ", listeners.Select(endpoint => endpoint.ToString())),
                listeners.Length == 0 ? InspectionStatus.Failed : InspectionStatus.Passed,
                listeners.Length == 0
                    ? B("Inspection.TcpMissing")
                    : B("Inspection.TcpReady"))
        };

        using var internet = OpenLocalMachine(RegistryViewForOs())
            .OpenSubKey(@"SOFTWARE\Microsoft\Rpc\Internet");
        var ports = internet?.GetValue("Ports") switch
        {
            string[] values => values,
            string value => [value],
            _ => null
        };
        items.Add(RpcPortConfigurationParser.Parse(
            ports,
            internet?.GetValue("PortsInternetAvailable") as string,
            internet?.GetValue("UseInternetPorts") as string));
        return Task.FromResult<IReadOnlyList<InspectionItem>>(items);
    }

    private static RegistryView RegistryViewForOs() =>
        global::System.Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32;

    private static RegistryKey OpenLocalMachine(RegistryView view) =>
        RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
}

internal sealed class FirewallInspectionSection : IInspectionSection
{
    private const int DomainProfile = 1;
    private const int PrivateProfile = 2;
    private const int PublicProfile = 4;
    public string Name => Legacy(NameText);
    public LocalizedText NameText => B("Category.Firewall");

    public Task<IReadOnlyList<InspectionItem>> InspectAsync(
        string? opcUserName,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows()) throw TextException<PlatformNotSupportedException>(B("Platform.Firewall"));
        object? policy = null;
        object? rulesObject = null;
        try
        {
            var type = Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true)!;
            policy = Activator.CreateInstance(type)
                ?? throw TextException<InvalidOperationException>(B("Firewall.CreateFailed"));
            var currentProfiles = Convert.ToInt32(Get(policy, "CurrentProfileTypes"));
            var items = new List<InspectionItem>();
            foreach (var (profile, name) in new[]
                     {
                         (DomainProfile, B("Firewall.Domain")),
                         (PrivateProfile, B("Firewall.Private")),
                         (PublicProfile, B("Firewall.Public"))
                     }.Where(item => (currentProfiles & item.Item1) != 0))
            {
                var enabled = Convert.ToBoolean(GetIndexed(policy, "FirewallEnabled", profile));
                items.Add(new InspectionItem(
                    B("Category.Firewall"),
                    B("Firewall.Profile", name),
                    enabled ? B("State.Enabled") : B("State.Off"),
                    enabled ? InspectionStatus.Information : InspectionStatus.Warning,
                    enabled ? B("Firewall.InboundRequired") : B("Firewall.DisabledNote")));
            }

            rulesObject = Get(policy, "Rules");
            var matches = new List<FirewallRuleSnapshot>();
            foreach (var ruleObject in (IEnumerable)rulesObject)
            {
                try
                {
                    var rule = new FirewallRuleSnapshot(
                        Convert.ToString(Get(ruleObject, "Name")) ?? string.Empty,
                        Convert.ToBoolean(Get(ruleObject, "Enabled")),
                        Convert.ToInt32(Get(ruleObject, "Direction")),
                        Convert.ToInt32(Get(ruleObject, "Action")),
                        Convert.ToInt32(Get(ruleObject, "Protocol")),
                        Convert.ToString(TryGet(ruleObject, "LocalPorts")),
                        Convert.ToString(TryGet(ruleObject, "ServiceName")),
                        Convert.ToInt32(Get(ruleObject, "Profiles")));
                    if (FirewallRuleClassifier.IsRelevant(rule, currentProfiles)) matches.Add(rule);
                }
                finally
                {
                    if (Marshal.IsComObject(ruleObject)) _ = Marshal.FinalReleaseComObject(ruleObject);
                }
            }

            items.Add(new InspectionItem(
                B("Category.Firewall"),
                B("Firewall.Inbound"),
                matches.Count == 0 ? B("Firewall.NoMatch") : B("Firewall.MatchCount", matches.Count),
                matches.Count == 0 ? InspectionStatus.Warning : InspectionStatus.Passed,
                matches.Count == 0
                    ? B("Firewall.NoMatchDetail")
                    : JoinText("; ", matches.Take(20).Select(rule =>
                        B("Firewall.RuleDetail", rule.Name.Length == 0 ? B("Firewall.Unnamed") : (object)rule.Name, (object?)rule.LocalPorts ?? B("Firewall.Any"), (object?)rule.ServiceName ?? B("Firewall.Unspecified"))))));
            return Task.FromResult<IReadOnlyList<InspectionItem>>(items);
        }
        finally
        {
            if (rulesObject is not null && Marshal.IsComObject(rulesObject))
                _ = Marshal.FinalReleaseComObject(rulesObject);
            if (policy is not null && Marshal.IsComObject(policy))
                _ = Marshal.FinalReleaseComObject(policy);
        }
    }

    private static object Get(object target, string name) =>
        target.GetType().InvokeMember(name, System.Reflection.BindingFlags.GetProperty,
            null, target, null)!;

    private static object? TryGet(object target, string name)
    {
        try { return Get(target, name); }
        catch (COMException) { return null; }
    }

    private static object GetIndexed(object target, string name, int index) =>
        target.GetType().InvokeMember(name, System.Reflection.BindingFlags.GetProperty,
            null, target, [index])!;
}

internal sealed class DcomInspectionSection : IInspectionSection
{
    private readonly IDcomDocumentConfigurationReader _reader;

    internal DcomInspectionSection()
        : this(new WindowsDcomDocumentConfigurationReader())
    {
    }

    internal DcomInspectionSection(IDcomDocumentConfigurationReader reader)
    {
        _reader = reader;
    }

    public string Name => "DCOM";

    public Task<IReadOnlyList<InspectionItem>> InspectAsync(
        string? opcUserName,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var items = new List<InspectionItem>
        {
            DcomDocumentRequirements.AuthenticationLevel(_reader.ReadAuthenticationLevel()),
            DcomDocumentRequirements.Protocols(_reader.ReadProtocols())
        };
        return Task.FromResult<IReadOnlyList<InspectionItem>>(items);
    }
}

internal sealed class UserInspectionSection(ILocalUserLookup users) : IInspectionSection
{
    public string Name => Legacy(NameText);
    public LocalizedText NameText => B("Category.OpcUser");

    public async Task<IReadOnlyList<InspectionItem>> InspectAsync(
        string? opcUserName,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(opcUserName))
        {
            return [new InspectionItem(B("Category.OpcUser"), B("User.InputName"), B("User.NotEntered"),
                InspectionStatus.Failed, B("User.EnterName"))
            {
                RequiredValueText = B("User.Requirement")
            }];
        }

        var result = await users.LookupAsync(opcUserName.Trim(), cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return [new InspectionItem(B("Category.OpcUser"), opcUserName.Trim(), B("User.QueryFailed"),
                InspectionStatus.Failed, B("Error.WithCode", result.Error!, result.Error!.Code))
            {
                RequiredValueText = B("User.Requirement")
            }];
        }

        var user = result.Value!;
        var status = user.State switch
        {
            LocalUserState.Enabled => InspectionStatus.Passed,
            LocalUserState.Missing => InspectionStatus.Failed,
            _ => InspectionStatus.Failed
        };
        return [new InspectionItem(B("Category.OpcUser"), user.UserName, UserStateText(user.State), status,
            user.Sid is null ? B("User.MissingDetail") : $"SID={user.Sid.Value}")
        {
            RequiredValueText = B("User.Requirement")
        }];
    }

    private static object UserStateText(LocalUserState state) => state switch
    {
        LocalUserState.Enabled => B("User.Enabled"),
        LocalUserState.Missing => B("User.Missing"),
        LocalUserState.Disabled => B("User.Disabled"),
        LocalUserState.Locked => B("User.Locked"),
        LocalUserState.Expired => B("User.Expired"),
        LocalUserState.MustChangePassword => B("User.MustChange"),
        _ => state.ToString()
    };
}

internal sealed class DllInspectionSection(IOpcDllService dlls) : IInspectionSection
{
    public string Name => "OPC DLL";

    public async Task<IReadOnlyList<InspectionItem>> InspectAsync(
        string? opcUserName,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = await dlls.CheckAsync(cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return [new InspectionItem(
                "OPC DLL",
                B("Dll.Check"),
                B("State.ReadFailed"),
                InspectionStatus.Failed,
                B("Display.GroupFailure", B("Display.AutomationFailure"), result.Error!.Stage, result.Error.Code, result.Error))
            {
                RequiredValueText = B("Dll.RequirementPair")
            }];
        }

        return result.Value!.Select(StatusItem).ToArray();
    }

    private static InspectionItem StatusItem(OpcDllStatus status)
    {
        var ready = status.State == OpcDllState.Ready;
        object current = status.State switch
        {
            OpcDllState.ReadFailed => B("State.ReadFailed"),
            OpcDllState.Ready => B("Dll.Ready"),
            OpcDllState.Missing => B("Dll.Missing"),
            OpcDllState.NeedsReplacementConfirmation => B("Dll.Different"),
            OpcDllState.InvalidPayload => B("Dll.Invalid"),
            OpcDllState.RegistrationFailed => status.RegistryValid
                ? B("Dll.ActivationFailed")
                : B("Dll.RegistrationInvalid"),
            _ => status.State.ToString()
        };
        var advice = status.State switch
        {
            OpcDllState.ReadFailed => "Dll.ReadAdvice",
            OpcDllState.Ready => "Dll.ReadyAdvice",
            OpcDllState.Missing => "Dll.InstallAdvice",
            OpcDllState.NeedsReplacementConfirmation => "Dll.ReplacementAdvice",
            OpcDllState.InvalidPayload => "Dll.PayloadAdvice",
            OpcDllState.RegistrationFailed => status.RegistryValid ? "Dll.RepairAdvice" : "Dll.RegisterAdvice",
            _ => "Dll.TargetPath"
        };
        return new InspectionItem(
            "OPC DLL",
            status.Definition.FileName,
            current,
            status.State == OpcDllState.ReadFailed ? InspectionStatus.ReadFailed :
                ready ? InspectionStatus.Passed : InspectionStatus.Failed,
            advice == "Dll.TargetPath" ? B(advice, status.TargetPath) : B(advice))
        {
            TechnicalDetail = ready ? null : B("Display.Technical", status.TargetPath, status.Definition.ProgId,
                status.State == OpcDllState.InvalidPayload ? status.SourcePath :
                status.CheckError is { } error ? B("Display.Cause", error.Stage, error.Code, error) : AsText("")),
            RequiredValueText = B("Dll.Requirement")
        };
    }
}
