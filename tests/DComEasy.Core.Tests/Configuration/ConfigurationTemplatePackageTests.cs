using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using DComEasy.Core.Configuration;

namespace DComEasy.Core.Tests.Configuration;

public sealed class ConfigurationTemplatePackageTests
{
    [Fact]
    public void Template_preserves_only_the_selected_repairs()
    {
        var sut = new ConfigurationTemplatePackageService();
        var template = ConfigurationTemplateTestData.Valid() with
        {
            SelectedRepairs = EnvironmentRepair.StartOpcEnum | EnvironmentRepair.OpcDaAuto
        };
        var package = sut.Serialize(template);
        Assert.True(package.IsSuccess);
        var restored = sut.Deserialize(package.Value!);
        Assert.True(restored.IsSuccess);
        Assert.Equal(template.SelectedRepairs, restored.Value!.SelectedRepairs);
        Assert.False(sut.Serialize(template with { SelectedRepairs = (EnvironmentRepair)128 }).IsSuccess);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Password_is_omitted_unless_explicitly_included(bool includePassword)
    {
        var sut = new ConfigurationTemplatePackageService();
        var template = ConfigurationTemplateTestData.Valid(password: "demo-测试");
        var result = includePassword ? sut.Serialize(template, includePassword: true) : sut.Serialize(template);
        Assert.True(result.IsSuccess);
        using var document = JsonDocument.Parse(result.Value!);
        var credential = document.RootElement.GetProperty("credential");
        Assert.Equal(includePassword, credential.TryGetProperty("password", out _));
        var restored = sut.Deserialize(result.Value!);
        Assert.True(restored.IsSuccess);
        Assert.Equal(template.Credential.UserName, restored.Value!.Credential.UserName);
        Assert.Equal(includePassword ? template.Credential.Password : null, restored.Value.Credential.Password);
    }

    [Fact]
    public void Formatting_a_template_does_not_disclose_the_password()
    {
        const string password = "example-not-for-logs";
        var template = ConfigurationTemplateTestData.Valid(password: password);
        Assert.DoesNotContain(password, template.Credential.ToString());
        Assert.DoesNotContain(password, template.ToString());
    }

    [Fact]
    public void Missing_password_round_trips_without_a_placeholder()
    {
        var sut = new ConfigurationTemplatePackageService();
        var template = ConfigurationTemplateTestData.Valid();
        var json = sut.Serialize(template with { Credential = new(template.Credential.UserName) });
        Assert.True(json.IsSuccess);
        Assert.Null(sut.Deserialize(json.Value!).Value!.Credential.Password);
    }

    [Fact]
    public void Legacy_invalid_and_oversized_files_have_distinct_errors()
    {
        var sut = new ConfigurationTemplatePackageService();
        Assert.Equal("legacy-format", sut.Deserialize("DCEASYDC"u8.ToArray()).Error?.Code);
        Assert.Equal("invalid-container", sut.Deserialize("{"u8.ToArray()).Error?.Code);
        Assert.Equal("package-too-large", sut.Deserialize(new byte[1024 * 1024 + 1]).Error?.Code);
    }

    [Fact]
    public void Password_must_be_a_nonempty_string_if_present()
    {
        var sut = new ConfigurationTemplatePackageService();
        var json = TemplateJson();
        var credential = json["credential"]!.AsObject();
        credential["password"] = null;
        Assert.Equal("schema-mismatch", sut.Deserialize(JsonSerializer.SerializeToUtf8Bytes(json)).Error?.Code);
        credential["password"] = "";
        Assert.Equal("credential-invalid", sut.Deserialize(JsonSerializer.SerializeToUtf8Bytes(json)).Error?.Code);
    }

    [Fact]
    public void Invalid_template_is_rejected_before_serialization()
    {
        var sut = new ConfigurationTemplatePackageService();

        Assert.Equal("schema-mismatch", sut.Serialize(
            ConfigurationTemplateTestData.Valid() with { SchemaFingerprint = "forged" }).Error?.Code);
    }

    [Fact]
    public void Missing_extra_and_wrong_type_json_fields_are_rejected_as_schema_mismatches()
    {
        var sut = new ConfigurationTemplatePackageService();

        var missing = TemplateJson();
        missing.Remove("includeEnvironmentRepairs");
        Assert.Equal("schema-mismatch", sut.Deserialize(
            JsonSerializer.SerializeToUtf8Bytes(missing)).Error?.Code);

        var extra = TemplateJson();
        extra["connectionHost"] = "must-not-be-imported";
        Assert.Equal("schema-mismatch", sut.Deserialize(
            JsonSerializer.SerializeToUtf8Bytes(extra)).Error?.Code);

        var wrongType = TemplateJson();
        wrongType["createdByVersion"] = 123;
        Assert.Equal("schema-mismatch", sut.Deserialize(
            JsonSerializer.SerializeToUtf8Bytes(wrongType)).Error?.Code);
    }

    private static JsonObject TemplateJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return JsonSerializer.SerializeToNode(ConfigurationTemplateTestData.Valid(), options)!
            .AsObject();
    }
}
