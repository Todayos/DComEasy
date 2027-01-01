namespace DComEasy.App;

internal enum CloseAction { Ask, MinimizeToTray, Exit }

internal sealed class ClosePreference
{
    private readonly string _path;

    internal ClosePreference(string? path = null) => _path = path ?? Path.Combine(
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
        "DComEasy", "close-action.txt");

    internal CloseAction Read()
    {
        try
        {
            return Enum.TryParse<CloseAction>(File.ReadAllText(_path), out var action)
                   && Enum.IsDefined(action) ? action : CloseAction.Ask;
        }
        catch (IOException) { return CloseAction.Ask; }
        catch (UnauthorizedAccessException) { return CloseAction.Ask; }
    }

    internal void Save(CloseAction action)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, action.ToString());
    }
}
