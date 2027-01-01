using DComEasy.Core.Common;
using DComEasy.Core.Configuration;

namespace DComEasy.App;

internal sealed class ConfigurationTemplateWorkflow(
    IConfigurationTemplatePackageService packageService,
    IConfigurationTemplateFileStore fileStore)
{
    internal async Task<OperationResult<bool>> ExportAsync(
        string path,
        ConfigurationTemplate template,
        CancellationToken token,
        bool includePassword = false)
    {
        var validation = ConfigurationTemplateSchema.Validate(template);
        if (!validation.IsSuccess)
            return OperationResult<bool>.Failure(validation.Error!);

        var package = packageService.Serialize(template, includePassword);
        if (!package.IsSuccess)
            return OperationResult<bool>.Failure(package.Error!);

        return await fileStore.WriteAtomicAsync(path, package.Value!, token)
            .ConfigureAwait(false);
    }

    internal async Task<OperationResult<ConfigurationTemplate>> ImportAsync(
        string path,
        CancellationToken token)
    {
        var file = await fileStore.ReadAsync(path, token).ConfigureAwait(false);
        if (!file.IsSuccess)
            return OperationResult<ConfigurationTemplate>.Failure(file.Error!);

        var template = packageService.Deserialize(file.Value!);
        if (!template.IsSuccess)
            return template;

        var validation = ConfigurationTemplateSchema.Validate(template.Value);
        return validation.IsSuccess
            ? OperationResult<ConfigurationTemplate>.Success(template.Value!)
            : OperationResult<ConfigurationTemplate>.Failure(validation.Error!);
    }
}
