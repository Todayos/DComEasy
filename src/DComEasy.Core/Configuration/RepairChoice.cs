using System.Globalization;
using DComEasy.Core.Environment;
using DComEasy.Core.Localization;

namespace DComEasy.Core.Configuration;

/// <summary>The repair options offered for a completed local inspection, before any user selection.</summary>
public sealed record RepairChoice(EnvironmentRepair Kind, string Name, string State, string Action)
{
    public string ShortName { get; init; } = Name;
    public string Tooltip { get; init; } = Name;

    public static bool CanRepair(InspectionItem item) =>
        item.NeedsAttention && item.Status != InspectionStatus.ReadFailed && (item.NameText?.Key switch
        {
            "Backend.Opc.Service" => item.ValueText?.Key is "Backend.State.InstalledStopped" or "Backend.State.ServiceMissing",
            "Backend.Opc.Version" or "Backend.Opc.Registration" => true,
            "Backend.Dcom.Protocols" => item.ValueText?.Key == "Backend.State.NotConfigured",
            _ => item.CategoryId == "OPC DLL" && ConfigurationRequest.DllRepair(item.Name) != EnvironmentRepair.None
                && item.ValueText?.Key is "Backend.Dll.Missing" or "Backend.Dll.Different"
                    or "Backend.Dll.ActivationFailed" or "Backend.Dll.RegistrationInvalid"
        });

    public static IEnumerable<RepairChoice> ForInspection(MachineInspectionSnapshot snapshot, CultureInfo culture)
    {
        var localizer = new TextLocalizer();
        string T(string key) => localizer.Render(LocalizedText.Resource(key), culture);
        string R(LocalizedText? text, string? fallback) => text is null ? fallback ?? "" : localizer.Render(text, culture);
        var repairable = snapshot.DiagnosticItems.Where(CanRepair).ToArray();
        // A single installer action fixes the component version, registration and missing OPCEnum service.
        var components = repairable.Where(item => item.CategoryId == "OPCEnum").ToArray();
        if (components.Length > 0)
        {
            var serviceOnly = components.Length == 1 && components[0].ValueText?.Key == "Backend.State.InstalledStopped";
            yield return new(serviceOnly ? EnvironmentRepair.StartOpcEnum : EnvironmentRepair.Components,
                T(serviceOnly ? "Backend.Display.ServiceFull" : "Backend.Display.Components"),
                string.Join(" / ", components.Select(i => R(i.ValueText, i.Value))),
                T(serviceOnly ? "Backend.Opc.StartRecommended" : "App.Configuration.RepairComponents"))
            {
                ShortName = T(serviceOnly ? "Backend.Display.Service" : "Backend.Display.Core")
            };
        }
        foreach (var item in repairable.Where(i => i.CategoryId != "OPCEnum"))
        {
            var state = R(item.ValueText, item.Value);
            var display = OpcDisplay.For(item);
            yield return item.NameText?.Key == "Backend.Dcom.Protocols"
                ? new(EnvironmentRepair.DefaultProtocol, T("App.MainForm_Designer.DefaultProtocols"), state,
                    T("App.Configuration.RestoreProtocol"))
                : new(ConfigurationRequest.DllRepair(item.Name), R(display?.FullName, item.Name), state, R(item.DetailText, item.Detail))
                {
                    ShortName = R(display?.Name, item.Name),
                    Tooltip = R(display?.Tooltip, item.Name)
                };
        }
    }
}
