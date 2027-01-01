using DComEasy.Core.Configuration;
using DComEasy.Core.Dcom;

namespace DComEasy.Core.Tests.Configuration;

public sealed class ConfigurationTemplateTests
{
    [Fact]
    public void Current_template_with_complete_permission_matrix_is_valid()
    {
        var template = ConfigurationTemplateTestData.Valid();

        var result = ConfigurationTemplateSchema.Validate(template);

        Assert.True(result.IsSuccess);
        Assert.Equal(ConfigurationTemplateSchema.Fingerprint, template.SchemaFingerprint);
        Assert.Equal(24, template.Permissions.Count);
    }

    [Fact]
    public void Missing_duplicate_or_unknown_permission_rows_are_rejected()
    {
        var valid = ConfigurationTemplateTestData.Valid();

        Assert.Equal("schema-mismatch", ConfigurationTemplateSchema.Validate(
            valid with { Permissions = valid.Permissions.Skip(1).ToArray() }).Error?.Code);
        Assert.Equal("schema-mismatch", ConfigurationTemplateSchema.Validate(
            valid with { Permissions = [.. valid.Permissions, valid.Permissions[0]] }).Error?.Code);
        Assert.Equal("schema-mismatch", ConfigurationTemplateSchema.Validate(
            valid with
            {
                Permissions = valid.Permissions.Select((row, index) => index == 0
                    ? row with { PrincipalKey = "S-1-5-999" }
                    : row).ToArray()
            }).Error?.Code);
    }

    [Theory]
    [InlineData(ConfigurationProtocolMode.Replace, 0, "protocol-required")]
    [InlineData((ConfigurationProtocolMode)99, 1, "schema-mismatch")]
    public void Invalid_protocol_shape_is_rejected(
        ConfigurationProtocolMode mode,
        int count,
        string code)
    {
        var valid = ConfigurationTemplateTestData.Valid();
        var protocols = Enumerable.Repeat("ncacn_ip_tcp", count).ToArray();

        var result = ConfigurationTemplateSchema.Validate(valid with
        {
            BasicConfiguration = valid.BasicConfiguration with
            {
                ProtocolMode = mode,
                Protocols = protocols
            }
        });

        Assert.Equal(code, result.Error?.Code);
    }

    [Fact]
    public void Invalid_fingerprint_credentials_and_permission_bits_are_rejected()
    {
        var valid = ConfigurationTemplateTestData.Valid();

        Assert.Equal("schema-mismatch", ConfigurationTemplateSchema.Validate(
            valid with { SchemaFingerprint = "wrong" }).Error?.Code);
        Assert.Equal("credential-invalid", ConfigurationTemplateSchema.Validate(
            valid with { Credential = valid.Credential with { UserName = "" } }).Error?.Code);
        Assert.Equal("schema-mismatch", ConfigurationTemplateSchema.Validate(
            valid with
            {
                Permissions = valid.Permissions.Select((row, index) => index == 0
                    ? row with { Rights = (DcomRights)128 }
                    : row).ToArray()
            }).Error?.Code);
    }

    [Fact]
    public void Protocols_must_already_be_normalized_and_unique()
    {
        var valid = ConfigurationTemplateTestData.Valid();
        var basic = valid.BasicConfiguration with { ProtocolMode = ConfigurationProtocolMode.Replace };

        Assert.Equal("protocol-invalid", ConfigurationTemplateSchema.Validate(valid with
        {
            BasicConfiguration = basic with { Protocols = [" ncacn_ip_tcp"] }
        }).Error?.Code);
        Assert.Equal("protocol-invalid", ConfigurationTemplateSchema.Validate(valid with
        {
            BasicConfiguration = basic with { Protocols = ["ncacn_ip_tcp", "NCACN_IP_TCP"] }
        }).Error?.Code);
    }
}
