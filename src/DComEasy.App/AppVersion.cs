using System.Reflection;

namespace DComEasy.App;

/// <summary>The product version embedded at build time, shared by the UI and reports.</summary>
internal static class AppVersion
{
    internal static string Display { get; } = Read();

    private static string Read()
    {
        // Do not use EntryAssembly: tests and other hosts have their own version.
        var assembly = typeof(AppVersion).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            // Preserve prerelease labels; keep build metadata out of compact user-facing text.
            return informational.Split('+', 2)[0];
        }
        return assembly.GetName().Version?.ToString(3) ?? "—";
    }
}
