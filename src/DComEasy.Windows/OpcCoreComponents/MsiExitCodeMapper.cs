using static DComEasy.Core.Common.BackendText;
namespace DComEasy.Windows.OpcCoreComponents;

internal sealed record MsiExecutionOutcome(
    bool Success,
    bool RestartRequired,
    string? ErrorMessage,
    string LogPath,
    int ExitCode)
{
    public DComEasy.Core.Localization.LocalizedText? ErrorText { get; init; }
    public MsiExecutionOutcome(bool Success, bool RestartRequired, object ErrorMessage, string LogPath, int ExitCode)
        : this(Success, RestartRequired, Legacy(ErrorMessage), LogPath, ExitCode)
    {
        ErrorText = AsText(ErrorMessage);
    }
}

internal static class MsiExitCodeMapper
{
    internal static MsiExecutionOutcome Map(int exitCode, string logPath) => exitCode switch
    {
        0 => new(true, false, null, logPath, exitCode),
        3010 => new(true, true, null, logPath, exitCode),
        1603 => new(false, false,
            B("Msi.Fatal", logPath), logPath, exitCode),
        1618 => new(false, false,
            B("Msi.Busy", logPath),
            logPath, exitCode),
        _ => new(false, false,
            B("Msi.Other", exitCode, logPath), logPath, exitCode)
    };
}
