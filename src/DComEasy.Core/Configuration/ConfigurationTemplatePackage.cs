using System.Text.Json;
using System.Text.Json.Serialization;
using DComEasy.Core.Common;
using static DComEasy.Core.Common.BackendText;

namespace DComEasy.Core.Configuration;

public interface IConfigurationTemplatePackageService
{
    OperationResult<byte[]> Serialize(ConfigurationTemplate template, bool includePassword = false);

    OperationResult<ConfigurationTemplate> Deserialize(ReadOnlyMemory<byte> package);
}

public sealed class ConfigurationTemplatePackageService : IConfigurationTemplatePackageService
{
    private const int MaximumPackageBytes = 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    public OperationResult<byte[]> Serialize(ConfigurationTemplate template, bool includePassword = false)
    {
        var validation = ConfigurationTemplateSchema.Validate(template);
        if (!validation.IsSuccess)
            return OperationResult<byte[]>.Failure(validation.Error!);

        if (!includePassword)
            template = template with { Credential = template.Credential with { Password = null } };

        try
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(template, JsonOptions);
            return json.Length <= MaximumPackageBytes
                ? OperationResult<byte[]>.Success(json)
                : Failure<byte[]>("package-too-large", B("Template.PackageTooLarge"));
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException)
        {
            return Failure<byte[]>("serialize-failed", B("Template.SerializeFailed"));
        }
    }

    public OperationResult<ConfigurationTemplate> Deserialize(ReadOnlyMemory<byte> package)
    {
        if (package.Length > MaximumPackageBytes)
            return Failure<ConfigurationTemplate>("package-too-large", B("Template.PackageTooLarge"));

        if (package.Span.StartsWith("DCEASYDC"u8))
            return Failure<ConfigurationTemplate>("legacy-format", B("Template.LegacyFormat"));

        if (package.Span.StartsWith(System.Text.Encoding.UTF8.Preamble))
            package = package[System.Text.Encoding.UTF8.Preamble.Length..];

        try
        {
            if (!HasExactJsonShape(package)) return SchemaMismatch();

            var template = JsonSerializer.Deserialize<ConfigurationTemplate>(package.Span, JsonOptions);
            var validation = ConfigurationTemplateSchema.Validate(template);
            return validation.IsSuccess
                ? OperationResult<ConfigurationTemplate>.Success(template!)
                : OperationResult<ConfigurationTemplate>.Failure(validation.Error!);
        }
        catch (JsonException)
        {
            return Failure<ConfigurationTemplate>("invalid-container", B("Template.InvalidContainer"));
        }
    }

    private static bool HasExactJsonShape(ReadOnlyMemory<byte> json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        string[] fields = ["schemaFingerprint", "createdAtUtc", "createdByVersion", "credential",
            "basicConfiguration", "permissions", "includeEnvironmentRepairs"];
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("selectedRepairs", out var repairs))
        {
            if (repairs.ValueKind != JsonValueKind.String) return false;
            fields = [.. fields, "selectedRepairs"];
        }
        if (!HasProperties(root, fields)
            || root.GetProperty("schemaFingerprint").ValueKind != JsonValueKind.String
            || root.GetProperty("createdAtUtc").ValueKind != JsonValueKind.String
            || root.GetProperty("createdByVersion").ValueKind != JsonValueKind.String
            || root.GetProperty("includeEnvironmentRepairs").ValueKind is not
                (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }

        var credential = root.GetProperty("credential");
        if (credential.ValueKind != JsonValueKind.Object) return false;
        var hasPassword = credential.TryGetProperty("password", out var password);
        if (!(hasPassword ? HasProperties(credential, "userName", "password") : HasProperties(credential, "userName"))
            || credential.GetProperty("userName").ValueKind != JsonValueKind.String
            || (hasPassword && password.ValueKind != JsonValueKind.String))
        {
            return false;
        }

        var basic = root.GetProperty("basicConfiguration");
        if (!HasProperties(basic, "authenticationLevel", "protocolMode", "protocols")
            || basic.GetProperty("authenticationLevel").ValueKind != JsonValueKind.String
            || basic.GetProperty("protocolMode").ValueKind != JsonValueKind.String
            || basic.GetProperty("protocols").ValueKind != JsonValueKind.Array
            || basic.GetProperty("protocols").EnumerateArray()
                .Any(item => item.ValueKind != JsonValueKind.String))
        {
            return false;
        }

        var permissions = root.GetProperty("permissions");
        return permissions.ValueKind == JsonValueKind.Array
               && permissions.EnumerateArray().All(permission =>
                   HasProperties(permission, "principalKey", "kind", "rights")
                   && permission.GetProperty("principalKey").ValueKind == JsonValueKind.String
                   && permission.GetProperty("kind").ValueKind == JsonValueKind.String
                   && permission.GetProperty("rights").ValueKind == JsonValueKind.String);
    }

    private static bool HasProperties(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object) return false;
        var properties = element.EnumerateObject().Select(property => property.Name).ToArray();
        return properties.Length == names.Length
               && properties.Distinct(StringComparer.Ordinal).Count() == names.Length
               && properties.ToHashSet(StringComparer.Ordinal).SetEquals(names);
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    private static OperationResult<ConfigurationTemplate> SchemaMismatch() =>
        Failure<ConfigurationTemplate>("schema-mismatch", B("Template.SchemaMismatch"));

    private static OperationResult<T> Failure<T>(string code, object message) =>
        OperationResult<T>.Failure(new OperationError(
            "configuration-template",
            code,
            message,
            ErrorConfidence.Confirmed));
}
