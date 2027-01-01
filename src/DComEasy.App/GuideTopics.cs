using DComEasy.Core.Connections;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;

namespace DComEasy.App;

internal enum GuideTopic
{
    Service, Disabled, Components, WindowsService, Diagnostic, Dcom, Configuration, Template,
    User, MissingUser, Account, Password, AccountManagement, Ping, Dns, Tcp135, Rpc, Port, Firewall, Network,
    Preview, DiscoveryAccess, OpcPort,
    Connection, Discovery, Access, Probe, Read, Monitor, TaskInput, Trend, Reports, Export, Clipboard
}

internal static class GuideTopics
{
    // Commands are fixed, read-only entry points. Never execute or copy text from the server.
    internal static string? Command(GuideTopic topic, int step) => (topic, step) switch
    {
        (GuideTopic.Service or GuideTopic.Rpc, 2) or (GuideTopic.Disabled or GuideTopic.WindowsService, 1) => "services.msc",
        (GuideTopic.Tcp135 or GuideTopic.Port, 2) => "resmon",
        (GuideTopic.Tcp135, 4) => "services.msc",
        (GuideTopic.Account, 2) => "compmgmt.msc",
        (GuideTopic.DiscoveryAccess, 3) => "dcomcnfg",
        (GuideTopic.AccountManagement, 3) => "control /name Microsoft.CredentialManager",
        (GuideTopic.Firewall, 1) or (GuideTopic.OpcPort, 2) => "wf.msc",
        _ => null
    };

    internal static bool NeedsHelp(InspectionItem item) => item.NeedsAttention;

    internal static void Inspection(DataGridViewCell cell, InspectionItem item)
    {
        if (!NeedsHelp(item)) return;
        var topic = item.NameText?.Key switch
        {
            "Backend.Opc.Service" => item.ValueText?.Key switch
            {
                "Backend.State.InstalledStopped" => GuideTopic.Service,
                "Backend.State.ServiceDisabled" => GuideTopic.Disabled,
                "Backend.State.ServiceMissing" => GuideTopic.Components,
                _ => GuideTopic.WindowsService
            },
            "Backend.Opc.Registration" or "Backend.Opc.Version" or "Backend.Dll.Check" => GuideTopic.Components,
            "Backend.Dcom.Authentication" or "Backend.Dcom.Protocols" => GuideTopic.Dcom,
            _ => item.CategoryId switch
            {
                "Backend.Category.Service" => GuideTopic.WindowsService,
                "OPC DLL" => GuideTopic.Components,
                "Backend.OpcSecurity.Category" => GuideTopic.Discovery,
                "Backend.Category.Firewall" => GuideTopic.Firewall,
                "Backend.Category.OpcUser" => item.ValueText?.Key switch
                {
                    "Backend.User.Missing" => GuideTopic.MissingUser,
                    "Backend.User.MustChange" => GuideTopic.Password,
                    "Backend.User.Disabled" or "Backend.User.Locked" or "Backend.User.Expired" => GuideTopic.Account,
                    _ => GuideTopic.User
                },
                "DCOM" or "Backend.Category.Permissions" => GuideTopic.Dcom,
                _ => GuideTopic.Diagnostic
            }
        };
        var fullDetail = Convert.ToString(cell.Value);
        if (item.CategoryId == "OPC DLL" && topic == GuideTopic.Components)
        {
            var key = item.DetailText?.Key switch
            {
                "Backend.Dll.PayloadAdvice" => "Package",
                "Backend.Dll.RegisterAdvice" => "Registration",
                "Backend.Dll.RepairAdvice" => "Activation",
                "Backend.Dll.ReplacementAdvice" => "Replacement",
                "Backend.Dll.InstallAdvice" => "Install",
                _ => "Component"
            };
            cell.Value = UiText.Get("App.Guide." + key);
        }
        else if (topic is GuideTopic.Service or GuideTopic.Disabled or GuideTopic.Components)
            cell.Value = UiText.Get("App.Guide." + (topic == GuideTopic.Service ? "Start"
                : topic == GuideTopic.Disabled ? "Disabled" : "Component"));
        TextSelectableDataGridView.AttachGuide(cell, topic);
        if (!string.IsNullOrEmpty(fullDetail) && !Equals(fullDetail, cell.Value))
            cell.ToolTipText += System.Environment.NewLine + fullDetail;
    }

    internal static void Network(DataGridViewCell cell, InspectionItem item)
    {
        if (!NeedsHelp(item)) return;
        var topic = item.CategoryId == "Backend.Network.Local" ? GuideTopic.Firewall : item.Name switch
        {
            "Ping" => GuideTopic.Ping,
            "DNS" => GuideTopic.Dns,
            "TCP 135" => GuideTopic.Tcp135,
            _ when item.NameText?.Key == "Backend.Network.Rpc" => GuideTopic.Rpc,
            _ when item.NameText?.Key is "Backend.Network.EnumPort" or "Backend.Network.ServerPort" =>
                item.DetailText?.Key switch
                {
                    "Backend.Network.OpcDenied" => item.NameText.Key == "Backend.Network.EnumPort"
                        ? GuideTopic.DiscoveryAccess : GuideTopic.Access,
                    "Backend.Network.VerifyOpc" => GuideTopic.User,
                    "Backend.Network.NeedRpc" => GuideTopic.Rpc,
                    _ => GuideTopic.OpcPort
                },
            _ when item.Name.StartsWith("TCP ", StringComparison.Ordinal) => GuideTopic.Port,
            _ => GuideTopic.Network
        };
        if (topic is GuideTopic.Ping or GuideTopic.Dns or GuideTopic.Tcp135 or GuideTopic.Port)
            cell.Value = UiText.Get("App.Guide." + topic);
        if (item.ValueText is { Key: "Backend.Probe.EndpointMapperPortFailed" or "Backend.Probe.CustomPortFailed",
                Arguments: [_, { Key: "Backend.Probe.PortTimeout" or "Backend.Probe.PortRefused" } reason] })
        {
            var value = cell.OwningRow!.Cells["NetworkValue"];
            value.ToolTipText = Convert.ToString(value.Value);
            value.Value = UiText.Get(reason.Key == "Backend.Probe.PortTimeout" ? "App.Guide.Timeout" : "App.Guide.Refused");
        }
        TextSelectableDataGridView.AttachGuide(cell, topic);
    }

    internal static string NextStep(GuideTopic topic) => UiText.Get(topic switch
    {
        GuideTopic.Network => "App.Progress.Retest",
        GuideTopic.Dns or GuideTopic.Port or GuideTopic.Tcp135 => "App.Guide.CheckNetwork",
        GuideTopic.User or GuideTopic.MissingUser or GuideTopic.Access or GuideTopic.DiscoveryAccess => "App.Guide.CheckUser",
        GuideTopic.Account or GuideTopic.Password => $"App.Guide.{topic}.Problem",
        GuideTopic.Connection or GuideTopic.Discovery => "App.Guide.SelectServer",
        GuideTopic.Components => "App.Guide.CheckComponents",
        _ => "App.Connection.UnknownFailureAction"
    });

    internal static GuideTopic Probe(ConnectionProbeResult result) => result.Stage switch
    {
        ProbeStage.Timeout => GuideTopic.Network,
        _ when result.Code is "0x800706BA" or "800706BA" => GuideTopic.Rpc,
        ProbeStage.Identity => GuideTopic.User,
        ProbeStage.NameResolution => GuideTopic.Dns,
        ProbeStage.RpcEndpoint => result.MessageText?.Key == "Backend.Probe.CustomPortFailed"
            ? GuideTopic.Port : GuideTopic.Tcp135,
        ProbeStage.LocalAutomation => GuideTopic.Components,
        ProbeStage.ServerDiscovery when result.Code is "0x80070005" or "80070005" => GuideTopic.DiscoveryAccess,
        _ when result.Code is "0x80070005" or "80070005" => GuideTopic.Access,
        ProbeStage.ServerDiscovery => GuideTopic.Discovery,
        ProbeStage.ClassResolution => GuideTopic.Connection,
        _ when result.Code is "0x80040154" or "0x80004002" => GuideTopic.Connection,
        _ => GuideTopic.Probe
    };

    internal static GuideTopic Error(string stage, string? code = null) => stage switch
    {
        "user.creation-required" => GuideTopic.MissingUser,
        "user.disabled" or "user.expired" or "user.locked" => GuideTopic.Account,
        "user.must-change-password" => GuideTopic.Password,
        "configuration.plan" or "dcom.preview" or "dcom.selection" => GuideTopic.Preview,
        "probe.input" or "discovery.input" => GuideTopic.Connection,
        "probe.identity" or "discovery.identity" => GuideTopic.User,
        "configuration-template" or "configuration-template-file" => GuideTopic.Template,
        "opcenum.start" => GuideTopic.WindowsService,
        _ when stage.StartsWith("discovery.", StringComparison.Ordinal) =>
            code is "0x80070005" or "80070005" ? GuideTopic.DiscoveryAccess : GuideTopic.Discovery,
        _ when stage.StartsWith("probe.", StringComparison.Ordinal) => GuideTopic.Probe,
        _ when stage.StartsWith("user.delete", StringComparison.Ordinal)
            || stage.StartsWith("credential.", StringComparison.Ordinal) => GuideTopic.AccountManagement,
        _ when stage.StartsWith("user.", StringComparison.Ordinal) => GuideTopic.User,
        _ when stage.StartsWith("dll.", StringComparison.Ordinal)
            || stage.StartsWith("opc-core-components", StringComparison.Ordinal) => GuideTopic.Components,
        _ when stage.StartsWith("environment.", StringComparison.Ordinal) => GuideTopic.Diagnostic,
        _ => GuideTopic.Configuration
    };
}
