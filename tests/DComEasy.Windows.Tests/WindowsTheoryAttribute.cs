namespace DComEasy.Windows.Tests;

/// <summary>Runs data-driven Windows tests only on platforms that support their APIs.</summary>
public sealed class WindowsTheoryAttribute : TheoryAttribute
{
    public WindowsTheoryAttribute()
    {
        if (!OperatingSystem.IsWindows())
            Skip = "Requires Windows security descriptor APIs.";
    }
}
