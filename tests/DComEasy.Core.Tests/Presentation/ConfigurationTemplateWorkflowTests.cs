using DComEasy.App;
using DComEasy.Core.Common;
using DComEasy.Core.Configuration;
using DComEasy.Core.Tests.Configuration;

namespace DComEasy.Core.Tests.Presentation;

public sealed class ConfigurationTemplateWorkflowTests
{
    [Fact]
    public async Task Import_failure_returns_error_without_publishing_a_partial_template()
    {
        var package = new FakePackageService
        {
            ImportError = new OperationError(
                "configuration-template",
                "invalid-container",
                "无效的 JSON 模板",
                ErrorConfidence.Confirmed)
        };
        var workflow = new ConfigurationTemplateWorkflow(
            package,
            new MemoryFileStore([1, 2, 3]));

        var result = await workflow.ImportAsync(
            "template.dc",
            default);

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal("invalid-container", result.Error?.Code);
    }

    [Fact]
    public async Task Export_validates_serializes_and_writes_the_complete_package()
    {
        var template = ConfigurationTemplateTestData.Valid();
        var package = new FakePackageService { ExportBytes = [7, 8, 9] };
        var files = new MemoryFileStore([]);
        var workflow = new ConfigurationTemplateWorkflow(package, files);

        var result = await workflow.ExportAsync(
            "template.dc",
            template,
            default);

        Assert.True(result.IsSuccess);
        Assert.Same(template, package.SerializedTemplate);
        Assert.Equal(new byte[] { 7, 8, 9 }, files.LastWrite);
        Assert.Equal("template.dc", files.LastWritePath);
    }

    [Fact]
    public async Task Read_failure_never_invokes_package_deserialization()
    {
        var package = new FakePackageService();
        var files = new MemoryFileStore([])
        {
            ReadError = new OperationError(
                "configuration-template-file", "read-failed", "读取失败",
                ErrorConfidence.Confirmed)
        };

        var result = await new ConfigurationTemplateWorkflow(package, files)
            .ImportAsync("template.dc", default);

        Assert.Equal("read-failed", result.Error?.Code);
        Assert.Equal(0, package.DeserializeCalls);
    }

    private sealed class FakePackageService : IConfigurationTemplatePackageService
    {
        public OperationError? ImportError { get; init; }
        public byte[] ExportBytes { get; init; } = [4, 5, 6];
        public ConfigurationTemplate Template { get; init; } = ConfigurationTemplateTestData.Valid();
        public ConfigurationTemplate? SerializedTemplate { get; private set; }
        public int DeserializeCalls { get; private set; }

        public OperationResult<byte[]> Serialize(
            ConfigurationTemplate template, bool includePassword = false)
        {
            SerializedTemplate = template;
            return OperationResult<byte[]>.Success(ExportBytes);
        }

        public OperationResult<ConfigurationTemplate> Deserialize(
            ReadOnlyMemory<byte> package)
        {
            DeserializeCalls++;
            return ImportError is null
                ? OperationResult<ConfigurationTemplate>.Success(Template)
                : OperationResult<ConfigurationTemplate>.Failure(ImportError);
        }
    }

    private sealed class MemoryFileStore(byte[] readBytes) : IConfigurationTemplateFileStore
    {
        public OperationError? ReadError { get; init; }
        public string? LastWritePath { get; private set; }
        public byte[]? LastWrite { get; private set; }

        public Task<OperationResult<byte[]>> ReadAsync(string path, CancellationToken token) =>
            Task.FromResult(ReadError is null
                ? OperationResult<byte[]>.Success(readBytes)
                : OperationResult<byte[]>.Failure(ReadError));

        public Task<OperationResult<bool>> WriteAtomicAsync(
            string path,
            ReadOnlyMemory<byte> data,
            CancellationToken token)
        {
            LastWritePath = path;
            LastWrite = data.ToArray();
            return Task.FromResult(OperationResult<bool>.Success(true));
        }
    }
}
