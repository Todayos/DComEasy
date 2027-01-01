using System.Text.Json;
using DComEasy.Core.Monitoring;

namespace DComEasy.App.Monitoring;

public sealed class MonitoringTaskStore
{
    private const int SchemaVersion = 3;
    private readonly string _directory;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public MonitoringTaskStore(string? directory = null)
    {
        _directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DComEasy", "monitoring-tasks");
    }

    public IReadOnlyList<MonitoringTaskDraft> Read(Action<Exception> onError)
    {
        ArgumentNullException.ThrowIfNull(onError);
        var definitions = new List<MonitoringTaskDraft>();
        if (!Directory.Exists(_directory)) return definitions;
        try
        {
            foreach (var path in Directory.EnumerateFiles(_directory, "*.json"))
            {
                if (path.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    using var json = JsonDocument.Parse(AtomicJsonFile.ReadText(path));
                    var root = json.RootElement;
                    if (root.ValueKind != JsonValueKind.Object
                        || !root.TryGetProperty("SchemaVersion", out var version)
                        || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var schema)
                        || !root.TryGetProperty("Task", out var task) || task.ValueKind != JsonValueKind.Object)
                        throw new InvalidDataException($"Invalid monitoring task document in '{path}'.");
                    MonitoringTaskDraft? draft = schema switch
                    {
                        1 => task.Deserialize<MonitoringTaskDefinition>(JsonOptions) is { } legacy
                            ? MonitoringTaskDraft.FromDefinition(legacy) : null,
                        2 or SchemaVersion => task.Deserialize<MonitoringTaskDraft>(JsonOptions),
                        _ => throw new InvalidDataException($"Unsupported monitoring task schema in '{path}'.")
                    };
                    if (draft is null || Path.GetFileNameWithoutExtension(path) != draft.TaskId.ToString("N")
                        || definitions.Any(item => item.TaskId == draft.TaskId))
                        throw new InvalidDataException($"Monitoring task identity does not match '{path}'.");
                    if (schema < SchemaVersion && draft.PreTriggerSeconds is >= 0 and <= 3600
                        && draft.PostTriggerSeconds is >= 0 and <= 3600)
                        draft = draft with
                        {
                            PreTriggerSeconds = Math.Min(draft.PreTriggerSeconds, MonitoringValidation.MaximumWindowSeconds),
                            PostTriggerSeconds = Math.Min(draft.PostTriggerSeconds, MonitoringValidation.MaximumWindowSeconds)
                        };
                    MonitoringValidation.ValidateDraft(draft, definitions);
                    definitions.Add(draft);
                }
                catch (Exception exception) when (exception is IOException
                    or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
                {
                    onError(exception);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            onError(exception);
        }
        return definitions.OrderBy(item => item.CreatedAtUtc).ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public void Save(MonitoringTaskDraft definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var existing = Read(_ => { });
        MonitoringValidation.ValidateDraft(definition, existing);
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, definition.TaskId.ToString("N") + ".json");
        AtomicJsonFile.Write(path, new MonitoringTaskFile(SchemaVersion, definition), JsonOptions);
    }

    public void Delete(Guid taskId)
    {
        if (taskId == Guid.Empty) throw new ArgumentException("Task identity cannot be empty.", nameof(taskId));
        File.Delete(Path.Combine(_directory, taskId.ToString("N") + ".json"));
    }
}

internal static class AtomicJsonFile
{
    internal static string ReadText(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
    internal static void Write<T>(string path, T value, JsonSerializerOptions options)
    {
        var temporary = path + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(value, options));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
