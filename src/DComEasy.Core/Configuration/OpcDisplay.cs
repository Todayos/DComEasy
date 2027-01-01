using DComEasy.Core.Environment;
using DComEasy.Core.Localization;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Core.Configuration;

public sealed record OpcDisplay(LocalizedText Category, LocalizedText Name, LocalizedText FullName)
{
    private static string? Vendor(string file) => ConfigurationRequest.DllRepair(file) switch
    {
        EnvironmentRepair.GbdaAut => "Graybox",
        EnvironmentRepair.OpcDaAuto => "OPC Foundation",
        _ => null
    };

    public static LocalizedText Interface(string file) => Vendor(file) is { } vendor
        ? B("Display.Interface", vendor) : B("Display.Automation");

    public static OpcDisplay? For(InspectionItem item)
    {
        if (item.CategoryId == "OPCEnum")
        {
            if (item.NameText?.Key == "Backend.Opc.Check")
                return new(B("Display.Runtime"), B("Display.RuntimeCheck"), B("Display.RuntimeCheck"));
            var key = item.NameText?.Key switch
            {
                "Backend.Opc.Version" => "Version",
                "Backend.Opc.Registration" => "Registration",
                "Backend.Opc.Service" => "Service",
                _ => null
            };
            if (key != null)
                return new(B("Display.Runtime"), B("Display." + key), B("Display." + key + "Full"));
        }
        if (item.CategoryId != "OPC DLL") return null;
        if (item.NameText?.Key == "Backend.Dll.Check")
            return new(B("Display.Automation"), B("Dll.Check"), B("Dll.Check"));
        var vendor = Vendor(item.Name);
        return vendor == null ? null : new(B("Display.Automation"), AsText(vendor),
            Interface(item.Name));
    }

    public LocalizedText Tooltip => B("Display.Tip", Category, FullName);

    public static LocalizedText? Problem(InspectionItem item)
    {
        if (item.CategoryId != "OPC DLL" || Vendor(item.Name) == null) return null;
        var key = item.ValueText?.Key switch
        {
            "Backend.State.ReadFailed" => "ReadUnverified",
            "Backend.Dll.Different" => "Different",
            "Backend.Dll.ActivationFailed" => "Activation",
            "Backend.Dll.RegistrationInvalid" => "RegistrationInvalid",
            "Backend.Dll.Invalid" => "Invalid",
            _ => null
        };
        return key == null ? null : B("Display." + key, Interface(item.Name));
    }

    public static LocalizedText PlanCategory(PlannedChange change) => change.Category switch
    {
        "OPC Core Components" => B("Display.Runtime"),
        "DLL" when ConfigurationRequest.DllRepair(Path.GetFileName(change.Target)) != EnvironmentRepair.None
            => B("Display.Automation"),
        _ => change.CategoryText ?? AsText(change.Category)
    };

    public static LocalizedText PlanTarget(PlannedChange change)
    {
        var file = Path.GetFileName(change.Target);
        if (change.Category == "DLL" && ConfigurationRequest.DllRepair(file) != EnvironmentRepair.None)
            return B("Display.File", Interface(file), change.Target);
        if (change.Category == "OPC Core Components")
            return B(change.DescriptionText?.Key == "Backend.Opc.StartPlan" ? "Display.ServiceFull" : "Display.Components");
        return change.TargetText ?? AsText(change.Target);
    }
}
