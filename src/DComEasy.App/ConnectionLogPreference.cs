namespace DComEasy.App;

internal sealed class ConnectionLogPreference
{
    private readonly string _path;
    internal ConnectionLogPreference(string? path = null) => _path = path ?? Path.Combine(
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
        "DComEasy", "connection-log-height.txt");

    internal int Read()
    {
        try
        {
            return int.TryParse(File.ReadAllText(_path), out var height) && height is >= 140 and <= 2000
                ? height : 220;
        }
        catch (IOException) { return 220; }
        catch (UnauthorizedAccessException) { return 220; }
    }

    internal void Save(int height)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, Math.Clamp(height, 140, 2000).ToString());
    }
}
