using System.Text;
using FluentAssertions;
using TADSS.Policy.Facts;
using TADSS.Policy.Sets;
using TADSS.Policy.Validation;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Policy.Sets;

/// <summary>UT-16: bộ đọc <c>manifest.json</c>.</summary>
public class ManifestParserTests
{
    private const string Sha = "8a57a786d767d773ea94650876123525f51ee3e3570e8d157718831fddee6595";

    private static string Manifest(string extra = "", string policies = $$"""[ { "path": "a.json", "sha256": "{{Sha}}" } ]""") => $$"""
        { "schemaVersion": 1, "setVersion": "2026-12-07.1", "currency": "VND", {{extra}}
          "routing": { "path": "routing.json", "sha256": "{{Sha}}" }, "policies": {{policies}} }
        """;

    private static IReadOnlyList<PolicyValidationError> Errors(string json) =>
        FluentActions.Invoking(() => ManifestParser.Parse(Encoding.UTF8.GetBytes(json)))
            .Should().Throw<PolicyValidationException>().Which.Errors;

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_ShippedManifest_ListsBothPoliciesAndRouting()
    {
        var manifest = ManifestParser.Parse(Encoding.UTF8.GetBytes(PolicySourceFactory.ShippedText(ManifestParser.FileName)));

        manifest.Currency.Should().Be("VND");
        manifest.Routing.Path.Should().Be("routing.json");
        manifest.Policies.Select(entry => entry.Path).Should().Equal("smashcourt-default.json", "smashcourt-mock.json");
        manifest.ReasonCodes.Should().BeEmpty();
        manifest.MetadataKeys.Should().BeEmpty();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_DeclaredReasonCodesAndMetadata_AreRead()
    {
        var manifest = ManifestParser.Parse(Encoding.UTF8.GetBytes(Manifest(
            """ "reasonCodes": ["GROUP_DEPOSIT"], "metadataKeys": { "market_segment": "text", "party_size": "number", "vip": "bool" }, """)));

        manifest.ReasonCodes.Should().BeEquivalentTo("GROUP_DEPOSIT");
        manifest.MetadataKeys.Should().BeEquivalentTo(new Dictionary<string, FieldType>
        {
            ["market_segment"] = FieldType.Text, ["party_size"] = FieldType.Number, ["vip"] = FieldType.Bool
        });
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(""" "reasonCodes": ["bad"], """, "manifest.json:$.reasonCodes[0]")]
    [InlineData(""" "reasonCodes": ["GROUP_DEPOSIT", "GROUP_DEPOSIT"], """, "manifest.json:$.reasonCodes[1]")]
    [InlineData(""" "metadataKeys": { "Segment": "text" }, """, "manifest.json:$.metadataKeys.Segment")]
    [InlineData(""" "metadataKeys": { "segment": "date" }, """, "manifest.json:$.metadataKeys.segment")]
    [InlineData(""" "extra": 1, """, "manifest.json:$.extra")]
    public void Parse_InvalidDeclarations_ReportPath(string extra, string expectedPath)
    {
        Errors(Manifest(extra)).Should().ContainSingle(e => e.Path == expectedPath);
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("""[ { "path": "../secret.json", "sha256": "00" } ]""", "manifest.json:$.policies[0].path")]
    [InlineData("""[ { "path": "sub/a.json", "sha256": "8a57a786d767d773ea94650876123525f51ee3e3570e8d157718831fddee6595" } ]""", "manifest.json:$.policies[0].path")]
    [InlineData("""[ { "path": "manifest.json", "sha256": "8a57a786d767d773ea94650876123525f51ee3e3570e8d157718831fddee6595" } ]""", "manifest.json:$.policies[0].path")]
    [InlineData("""[ { "path": "a.json", "sha256": "8A57A786D767D773EA94650876123525F51EE3E3570E8D157718831FDDEE6595" } ]""", "manifest.json:$.policies[0].sha256")]
    [InlineData("""[ ]""", "manifest.json:$.policies")]
    public void Parse_InvalidEntries_ReportPath(string policies, string expectedPath)
    {
        Errors(Manifest(policies: policies)).Should().Contain(e => e.Path == expectedPath);
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("\"setVersion\": \"2026-12-07.1\"", "\"setVersion\": \"bản 1\"", "manifest.json:$.setVersion")]
    [InlineData("\"currency\": \"VND\"", "\"currency\": \"vnd\"", "manifest.json:$.currency")]
    [InlineData("\"schemaVersion\": 1", "\"schemaVersion\": 3", "manifest.json:$.schemaVersion")]
    public void Parse_InvalidIdentity_ReportsPath(string from, string to, string expectedPath)
    {
        Errors(Manifest().Replace(from, to)).Should().ContainSingle(e => e.Path == expectedPath);
    }

    /// <summary>Manifest hỏng hoặc sai dạng ở từng cấp: báo lỗi có tiền tố tên file và đường dẫn thay vì ném lỗi lạ.</summary>
    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("""{ "schemaVersion": 1, """, "manifest.json:$")]
    [InlineData("""[ { "schemaVersion": 1 } ]""", "manifest.json:$")]
    public void Parse_MalformedDocument_ReportsRoot(string json, string expectedPath)
    {
        Errors(json).Should().ContainSingle(e => e.Path == expectedPath);
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(""" "metadataKeys": ["segment"], """, "manifest.json:$.metadataKeys")]
    [InlineData(""" "metadataKeys": { "vip": "bool", "vip": "text" }, """, "manifest.json:$.metadataKeys.vip")]
    public void Parse_MalformedMetadataKeys_ReportPath(string extra, string expectedPath)
    {
        Errors(Manifest(extra)).Should().ContainSingle(e => e.Path == expectedPath);
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("\"policies\": [ {", "\"policies\": [ \"a.json\", {", "manifest.json:$.policies[0]")]
    [InlineData("\"routing\": {", "\"routing\": \"routing.json\", \"x\": {", "manifest.json:$.routing")]
    public void Parse_EntryNotObject_ReportsPath(string from, string to, string expectedPath)
    {
        Errors(Manifest().Replace(from, to)).Should().ContainSingle(e => e.Path == expectedPath);
    }
}
