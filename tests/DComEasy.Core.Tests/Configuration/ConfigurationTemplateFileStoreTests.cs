using DComEasy.Core.Configuration;

namespace DComEasy.Core.Tests.Configuration;

public sealed class ConfigurationTemplateFileStoreTests
{
    [Fact]
    public async Task Failed_atomic_write_preserves_existing_destination_and_removes_temporary_file()
    {
        var directory = Directory.CreateTempSubdirectory("dcomeasy-template-");
        try
        {
            var path = Path.Combine(directory.FullName, "template.dc");
            await File.WriteAllBytesAsync(path, [1, 2, 3]);
            var store = new ConfigurationTemplateFileStore(new FailingAtomicWriter());

            var result = await store.WriteAtomicAsync(path, new byte[] { 9, 9 }, default);

            Assert.False(result.IsSuccess);
            Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(path));
            Assert.Equal(["template.dc"], Directory.GetFiles(directory.FullName)
                .Select(file => Path.GetFileName(file)!).ToArray());
        }
        finally
        {
            Directory.Delete(directory.FullName, recursive: true);
        }
    }

    [Fact]
    public async Task Successful_atomic_write_replaces_destination_and_can_be_read()
    {
        var directory = Directory.CreateTempSubdirectory("dcomeasy-template-");
        try
        {
            var path = Path.Combine(directory.FullName, "template.dc");
            await File.WriteAllBytesAsync(path, [1, 2, 3]);
            var store = new ConfigurationTemplateFileStore();

            var written = await store.WriteAtomicAsync(path, new byte[] { 7, 8, 9 }, default);
            var read = await store.ReadAsync(path, default);

            Assert.True(written.IsSuccess);
            Assert.True(read.IsSuccess);
            Assert.Equal(new byte[] { 7, 8, 9 }, read.Value);
        }
        finally
        {
            Directory.Delete(directory.FullName, recursive: true);
        }
    }

    [Fact]
    public async Task Invalid_paths_missing_directories_and_oversized_files_are_rejected()
    {
        var store = new ConfigurationTemplateFileStore();
        Assert.Equal("path-invalid", (await store.ReadAsync("", default)).Error?.Code);
        Assert.Equal("directory-missing", (await store.WriteAtomicAsync(
            Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "a.dc"),
            new byte[] { 1 }, default)).Error?.Code);

        var directory = Directory.CreateTempSubdirectory("dcomeasy-template-");
        try
        {
            var path = Path.Combine(directory.FullName, "large.dc");
            await File.WriteAllBytesAsync(path, new byte[1024 * 1024 + 1]);
            Assert.Equal("package-too-large", (await store.ReadAsync(path, default)).Error?.Code);
        }
        finally
        {
            Directory.Delete(directory.FullName, recursive: true);
        }
    }

    private sealed class FailingAtomicWriter : IAtomicFileWriter
    {
        public Task WriteAsync(
            string temporaryPath,
            ReadOnlyMemory<byte> data,
            CancellationToken token) => throw new IOException("simulated failure");
    }
}
