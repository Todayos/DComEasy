namespace DComEasy.Windows.Tests;

/// <summary>Runs native Windows tests only on platforms that support their APIs.</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute()
    {
        if (!OperatingSystem.IsWindows())
            Skip = "Requires Windows COM interop.";
    }
}
