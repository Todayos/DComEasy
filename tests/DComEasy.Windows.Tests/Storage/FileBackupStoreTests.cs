using System.Security.Cryptography;
using DComEasy.Core.Environment;
using DComEasy.Windows.Storage;

namespace DComEasy.Windows.Tests.Storage;

public sealed class FileBackupStoreTests
{
    [Fact]
    public async Task Backup_writes_matching_sha256()
    {
        using var temp = new TestDirectory();
        var store = new FileBackupStore(temp.Path);

        var path = await store.SaveAsync("dcom", new byte[] { 1, 2, 3 }, default);

        Assert.True(File.Exists(path));
        Assert.Equal(
            Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path))),
            await File.ReadAllTextAsync(path + ".sha256"));
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("bad/name")]
    public async Task Backup_rejects_unsafe_category(string category)
    {
        using var temp = new TestDirectory();
        var store = new FileBackupStore(temp.Path);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            store.SaveAsync(category, new byte[] { 1 }, default));
    }

    [Fact]
    public async Task Backup_metadata_survives_a_new_store_instance()
    {
        using var temp = new TestDirectory();
        var content = new byte[] { 4, 5, 6 };
        var digest = Convert.ToHexString(SHA256.HashData(content));
        var first = new FileBackupStore(temp.Path);
        var path = await first.SaveWithMetadataAsync(
            "dll-test.dll",
            content,
            new BackupMetadata(Path.Combine(temp.Path, "target", "test.dll"), digest),
            default);

        var metadata = await new FileBackupStore(temp.Path).ReadMetadataAsync(path, default);

        Assert.NotNull(metadata);
        Assert.Equal(digest, metadata.Sha256);
        Assert.EndsWith(Path.Combine("target", "test.dll"), metadata.TargetPath);
    }
}
