using System.Text.Json;

namespace DComEasy.App;

internal sealed record ConnectionHistoryEntry(Guid Id, DateTimeOffset StartedAt, string Host, string Port,
    string ProgId, string Clsid, string UserName, bool Success, string Details)
{
    public TimeSpan? CancelledAfter { get; init; }
}

internal sealed class ConnectionHistoryStore(string? directory = null)
{
    private readonly string _directory = directory ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DComEasy", "connection-history");

    internal void Save(ConnectionHistoryEntry entry)
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, entry.Id.ToString("N") + ".json");
        var temporary = path + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(entry));
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    internal void Delete(Guid id) => File.Delete(Path.Combine(_directory, id.ToString("N") + ".json"));

    internal IReadOnlyList<ConnectionHistoryEntry> Read(Action<Exception> onError)
    {
        var entries = new List<ConnectionHistoryEntry>();
        if (!Directory.Exists(_directory)) return entries;
        try
        {
            foreach (var path in Directory.EnumerateFiles(_directory, "*.json"))
            {
                try
                {
                    var entry = JsonSerializer.Deserialize<ConnectionHistoryEntry>(File.ReadAllText(path));
                    if (entry is not null) entries.Add(entry);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
                { onError(exception); }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { onError(exception); }
        return entries.OrderByDescending(entry => entry.StartedAt).ToArray();
    }
}
