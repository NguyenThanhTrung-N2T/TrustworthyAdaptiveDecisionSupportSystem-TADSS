using System.Text.Json.Nodes;
using FluentAssertions;
using TADSS.Policy.Validation;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Policy.Validation;

/// <summary>UT-16: bộ kiểm ngữ nghĩa của file chính sách (V1, V5–V8, V10), gom đủ lỗi.</summary>
public class PolicyDocumentValidatorTests
{
    private static IReadOnlyList<PolicyValidationError> Errors(JsonNode json, params string[] extraReasonCodes)
    {
        var act = () => PolicyTestContext.Parse(json, PolicyTestContext.Default(PolicyTestContext.SampleMetadataKeys, extraReasonCodes));
        return act.Should().Throw<PolicyValidationException>().Which.Errors;
    }

    private static JsonObject Minimal(Action<JsonObject> change)
    {
        var json = PolicyTestContext.MinimalJson();
        change(json);
        return json;
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("schemaVersion", "2", "$.schemaVersion")]
    [InlineData("name", "\"ab\"", "$.name")]
    [InlineData("name", "\"Smashcourt-Default\"", "$.name")]
    [InlineData("name", "\"-default\"", "$.name")]
    [InlineData("version", "\"\"", "$.version")]
    [InlineData("version", "\"1.0.0-preview.123456789\"", "$.version")]
    [InlineData("currency", "\"vnd\"", "$.currency")]
    [InlineData("currency", "\"VNDX\"", "$.currency")]
    public void Validate_InvalidIdentity_ReportsPath(string key, string value, string expectedPath)
    {
        Errors(Minimal(json => json[key] = JsonNode.Parse(value))).Should().ContainSingle(e => e.Path == expectedPath);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_BaseWithoutFinalUnconditionalRule_IsRejected()
    {
        var json = Minimal(j => PolicyTestContext.Item(j, "base", 1)["when"] =
            JsonNode.Parse("""{ "field": "customer.isGuest", "op": "==", "value": false }"""));

        Errors(json).Should().ContainSingle(e => e.Path == "$.base");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_UnconditionalRuleBeforeLast_IsRejected()
    {
        var json = Minimal(j => PolicyTestContext.Item(j, "base", 0).Remove("when"));

        Errors(json).Should().ContainSingle(e => e.Path == "$.base[0]");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_EmptyBase_IsRejected()
    {
        Errors(Minimal(j => j["base"] = new JsonArray())).Should().ContainSingle(e => e.Path == "$.base");
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(1.2, "$.base[1].rate")]
    [InlineData(-0.1, "$.base[1].rate")]
    [InlineData(0.12345, "$.base[1].rate")]
    public void Validate_RateOutOfRangeOrTooPrecise_IsRejected(double rate, string expectedPath)
    {
        Errors(Minimal(j => PolicyTestContext.Item(j, "base", 1)["rate"] = (decimal)rate))
            .Should().ContainSingle(e => e.Path == expectedPath);
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("""{ "floor": 0.6, "ceiling": 0.5 }""", "$.bounds")]
    [InlineData("""{ "floor": 0, "ceiling": 1.5 }""", "$.bounds.ceiling")]
    [InlineData("""{ "floor": -0.1, "ceiling": 1 }""", "$.bounds.floor")]
    [InlineData("""{ "floor": 0, "ceiling": 1, "step": 0 }""", "$.bounds.step")]
    [InlineData("""{ "floor": 0, "ceiling": 1, "step": 0.00001 }""", "$.bounds.step")]
    public void Validate_InvalidBounds_IsRejected(string bounds, string expectedPath)
    {
        Errors(Minimal(j => j["bounds"] = JsonNode.Parse(bounds))).Should().ContainSingle(e => e.Path == expectedPath);
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("multiply", -1)]
    [InlineData("multiply", 10.5)]
    [InlineData("add", 1.5)]
    [InlineData("add", -1.5)]
    [InlineData("capAt", 0.12345)]
    [InlineData("capAt", 1.1)]
    [InlineData("floorAt", -0.2)]
    public void Validate_AdjustmentOutOfBounds_IsRejected(string op, double value)
    {
        Errors(PolicyTestContext.WithAdjustment(op, (decimal)value)).Should().ContainSingle(e => e.Path == "$.adjustments[0].value");
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("multiply", 10)]
    [InlineData("multiply", 0)]
    [InlineData("add", -1)]
    [InlineData("add", 0.05)]
    [InlineData("capAt", 0.3)]
    [InlineData("floorAt", 1)]
    public void Validate_AdjustmentAtEdges_IsAccepted(string op, double value)
    {
        var act = () => PolicyTestContext.Parse(PolicyTestContext.WithAdjustment(op, (decimal)value));

        act.Should().NotThrow();
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("MY_CODE")]
    [InlineData("tier_deposit")]
    [InlineData("FALLBACK_STRATEGY_TIMEOUT")]
    public void Validate_UnknownOrMalformedReasonCode_IsRejected(string reasonCode)
    {
        Errors(Minimal(j => PolicyTestContext.Item(j, "base", 0)["reasonCode"] = reasonCode))
            .Should().ContainSingle(e => e.Path == "$.base[0].reasonCode");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_ReasonCodeDeclaredInManifest_IsAccepted()
    {
        var json = Minimal(j => PolicyTestContext.Item(j, "base", 0)["reasonCode"] = "GROUP_DEPOSIT");

        var act = () => PolicyTestContext.Parse(json, PolicyTestContext.Default(null, "GROUP_DEPOSIT"));

        act.Should().NotThrow();
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a-rule-name-that-is-longer-than-sixty-four-characters-for-sure-xyz")]
    public void Validate_BlankOrTooLongRuleName_ReportsPath(string name)
    {
        Errors(Minimal(j => PolicyTestContext.Item(j, "base", 1)["name"] = name))
            .Should().ContainSingle(e => e.Path == "$.base[1].name");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_DuplicateRuleNameAcrossSections_ReportsSecondOccurrence()
    {
        Errors(Minimal(j => PolicyTestContext.Item(j, "base", 1)["name"] = "high-value"))
            .Should().ContainSingle(e => e.Path == "$.base[1].name");
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Khách {customer.age} tuổi.")]
    [InlineData("Phân khúc {metadata.unknown}.")]
    [InlineData("{customer.tier}")]
    [InlineData(" {totalPrice} {currency} ")]
    public void Validate_InvalidReasonText_IsRejected(string reason)
    {
        Errors(Minimal(j => PolicyTestContext.Item(j, "base", 1)["reason"] = reason))
            .Should().ContainSingle(e => e.Path == "$.base[1].reason");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_ReasonTooLong_IsRejected()
    {
        Errors(Minimal(j => PolicyTestContext.Item(j, "base", 1)["reason"] = new string('x', PolicyDocumentValidator.MaxReasonLength + 1)))
            .Should().ContainSingle(e => e.Path == "$.base[1].reason");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_PlaceholderOfDeclaredMetadata_IsAccepted()
    {
        var json = Minimal(j => PolicyTestContext.Item(j, "base", 1)["reason"] = "Phân khúc {metadata.market_segment}, hạng {customer.tier}.");

        var act = () => PolicyTestContext.Parse(json, PolicyTestContext.Default(PolicyTestContext.SampleMetadataKeys));

        act.Should().NotThrow();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_BlankRecommendationText_IsRejected()
    {
        var json = Minimal(j => (PolicyTestContext.Item(j, "approvalGates", 0)["recommendations"]?[0] as JsonObject
            ?? throw new InvalidOperationException("Thiếu khuyến nghị mẫu."))["text"] = " ");

        Errors(json).Should().ContainSingle(e => e.Path == "$.approvalGates[0].recommendations[0].text");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_RecommendationTextOnlyPlaceholder_IsRejected()
    {
        var json = Minimal(j => (PolicyTestContext.Item(j, "approvalGates", 0)["recommendations"]?[0] as JsonObject
            ?? throw new InvalidOperationException("Thiếu khuyến nghị mẫu."))["text"] = "{metadata.market_segment}");

        Errors(json).Should().ContainSingle(e => e.Path == "$.approvalGates[0].recommendations[0].text");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_SeveralSemanticErrors_AreAllReported()
    {
        var json = Minimal(j =>
        {
            j["name"] = "X";
            PolicyTestContext.Item(j, "base", 0)["rate"] = 1.5m;
            PolicyTestContext.Item(j, "approvalGates", 0)["reasonCode"] = "UNKNOWN_CODE";
            PolicyTestContext.Item(j, "base", 1)["name"] = "guest";
        });

        Errors(json).Select(e => e.Path).Should().BeEquivalentTo(
            "$.name", "$.base[0].rate", "$.approvalGates[0].reasonCode", "$.base[1].name");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_ValidDocument_HasNoErrors()
    {
        var document = PolicyTestContext.Parse(PolicyTestContext.MinimalJson());

        PolicyDocumentValidator.Validate(document, PolicyTestContext.Default()).Should().BeEmpty();
    }
}
