namespace DComEasy.Windows.Storage;

internal static class DComEasyDataPaths
{
    internal static string LogsDirectory => Path.Combine(
        global::System.Environment.GetFolderPath(
            global::System.Environment.SpecialFolder.CommonApplicationData),
        "DComEasy", "Logs");
}
