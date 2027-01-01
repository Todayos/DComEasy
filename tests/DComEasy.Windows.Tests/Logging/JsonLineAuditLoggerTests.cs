using System.Text.Json;
using DComEasy.Windows.Logging;

namespace DComEasy.Windows.Tests.Logging;

public sealed class JsonLineAuditLoggerTests
{
    [Fact]
    public void Default_log_directory_is_under_program_data()
    {
        Assert.Equal(
            Path.Combine(
                global::System.Environment.GetFolderPath(
                    global::System.Environment.SpecialFolder.CommonApplicationData),
                "DComEasy", "Logs"),
            JsonLineAuditLogger.DefaultLogDirectory);
    }

    [Theory]
    [InlineData("password")]
    [InlineData("UserCredential")]
    [InlineData("CLIENT_SECRET")]
    public async Task Logger_rejects_sensitive_field_names(string fieldName)
    {
        using var temp = new TestDirectory();
        var logger = new JsonLineAuditLogger(temp.Path);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            logger.WriteAsync(
                "user.check",
                new Dictionary<string, object?> { [fieldName] = "sensitive" },
                default));
    }

    [Fact]
    public async Task Logger_writes_one_json_object_per_line()
    {
        using var temp = new TestDirectory();
        var logger = new JsonLineAuditLogger(temp.Path);

        await logger.WriteAsync(
            "environment.scan",
            new Dictionary<string, object?> { ["ready"] = true },
            default);

        var file = Assert.Single(Directory.GetFiles(temp.Path, "*.jsonl"));
        var line = Assert.Single(await File.ReadAllLinesAsync(file));
        using var document = JsonDocument.Parse(line);
        Assert.Equal("environment.scan", document.RootElement.GetProperty("eventName").GetString());
        Assert.True(document.RootElement.GetProperty("fields").GetProperty("ready").GetBoolean());
    }

    [Fact]
    public async Task Writable_validation_fails_when_log_path_is_a_file()
    {
        using var temp = new TestDirectory();
        var file = Path.Combine(temp.Path, "not-a-directory");
        await File.WriteAllTextAsync(file, "occupied");
        var logger = new JsonLineAuditLogger(file);

        await Assert.ThrowsAnyAsync<IOException>(() => logger.ValidateWritableAsync(default));
    }

    [Fact]
    public async Task Writable_validation_leaves_no_probe_file()
    {
        using var temp = new TestDirectory();
        var directory = Path.Combine(temp.Path, "logs");
        var logger = new JsonLineAuditLogger(directory);

        await logger.ValidateWritableAsync(default);

        Assert.True(Directory.Exists(directory));
        Assert.Empty(Directory.GetFiles(directory));
    }

    [Fact]
    public async Task Probe_delete_failure_does_not_keep_write_lock()
    {
        using var temp = new TestDirectory();
        var logger = new JsonLineAuditLogger(
            temp.Path,
            _ => throw new IOException("无法删除探针"));

        await Assert.ThrowsAsync<IOException>(() => logger.ValidateWritableAsync(default));
        await logger.WriteAsync("after.failed.preflight", new Dictionary<string, object?>(), default)
            .WaitAsync(TimeSpan.FromSeconds(2));
    }
}
