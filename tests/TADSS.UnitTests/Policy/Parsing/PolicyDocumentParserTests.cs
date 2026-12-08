using System.Text.Json.Nodes;
using FluentAssertions;
using Shared.DecisionContractSDK.Enums;
using TADSS.Policy.Conditions;
using TADSS.Policy.Documents;
using TADSS.Policy.Facts;
using TADSS.Policy.Validation;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Policy.Parsing;

/// <summary>UT-16: bộ đọc JSON nghiêm ngặt của file chính sách (cấu trúc, khóa lạ, kiểu, điều kiện V2–V4, khuyến nghị V9).</summary>
public class PolicyDocumentParserTests
{
    private static IReadOnlyList<PolicyValidationError> Errors(JsonNode json, IReadOnlyDictionary<string, FieldType>? metadataKeys = null)
    {
        var act = () => PolicyTestContext.Parse(json, PolicyTestContext.Default(metadataKeys));
        return act.Should().Throw<PolicyValidationException>().Which.Errors;
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_MinimalDocument_BuildsRecords()
    {
        var document = PolicyTestContext.Parse(PolicyTestContext.MinimalJson());

        document.Should().BeEquivalentTo(new
        {
            SchemaVersion = 1, Name = "test-policy", Version = "1.0.0", Currency = "VND",
            Bounds = new DepositBounds(0m, 1m, null)
        });
        document.RejectGates.Should().BeEmpty();
        document.Adjustments.Should().BeEmpty();
        var gate = document.ApprovalGates.Should().ContainSingle().Subject;
        gate.When.Should().BeOfType<CompareCondition>().Which.Should().BeEquivalentTo(
            new { Field = "totalPrice", Op = CompareOperator.Ge, RefField = (string?)null });
        ((CompareCondition)gate.When).Values.Should().Equal(FieldValue.Of(2_000_000m));
        gate.Recommendations.Should().Equal(new RecommendationSpec(RecommendationType.REQUIRE_APPROVAL, "Manager xem xét."));
        document.Base.Select(rule => rule.Rate).Should().Equal(0.5m, 0.3m);
        document.Base[1].When.Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_FullConditionGrammar_BuildsTree()
    {
        var json = PolicyTestContext.WithGateCondition("""
            { "all": [
                { "any": [ { "field": "customer.tier", "op": "in", "value": ["SILVER", "GOLD"] },
                           { "not": { "field": "demand.occupancyRate", "op": "exists" } } ] },
                { "field": "customer.history.paymentExpiredCount", "op": ">", "ref": "customer.history.completedCount" },
                { "field": "localHour", "op": "between", "value": [17, 21] },
                { "field": "metadata.market_segment", "op": "notIn", "value": ["Corporate"] }
            ] }
            """);

        var document = PolicyTestContext.Parse(json, PolicyTestContext.Default(PolicyTestContext.SampleMetadataKeys));

        var all = document.ApprovalGates[0].When.Should().BeOfType<AllCondition>().Subject;
        all.Items.Should().HaveCount(4);
        var any = all.Items[0].Should().BeOfType<AnyCondition>().Subject;
        any.Items[1].Should().BeOfType<NotCondition>().Which.Inner.Should().BeOfType<CompareCondition>()
            .Which.Op.Should().Be(CompareOperator.Exists);
        all.Items[1].Should().BeOfType<CompareCondition>().Which.RefField.Should().Be("customer.history.completedCount");
        ((CompareCondition)all.Items[2]).Values.Should().Equal(FieldValue.Of(17m), FieldValue.Of(21m));
        ((CompareCondition)all.Items[3]).Op.Should().Be(CompareOperator.NotIn);
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("{ \"schemaVersion\": 1, }")]
    [InlineData("// chú thích\n{ \"schemaVersion\": 1 }")]
    [InlineData("{ \"schemaVersion\": ")]
    public void Parse_InvalidJsonOrCommentsOrTrailingComma_ReportsRoot(string json)
    {
        var act = () => PolicyTestContext.Parse(json);

        act.Should().Throw<PolicyValidationException>().Which.Errors.Should().ContainSingle(e => e.Path == "$");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_RootNotObject_ReportsRoot()
    {
        Errors(new JsonArray()).Should().ContainSingle(e => e.Path == "$");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_StageBKeyAtTopLevel_ReportsSingleErrorAtThatPath()
    {
        var json = PolicyTestContext.MinimalJson();
        json["allowRiskDiscount"] = true;

        Errors(json).Should().ContainSingle().Which.Should().Match<PolicyValidationError>(
            e => e.Path == "$.allowRiskDiscount" && e.Message.Contains("đợt B"));
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("bounds", "$.bounds.extra")]
    [InlineData("base", "$.base[0].extra")]
    [InlineData("approvalGates", "$.approvalGates[0].extra")]
    [InlineData("condition", "$.approvalGates[0].when.extra")]
    [InlineData("recommendation", "$.approvalGates[0].recommendations[0].extra")]
    [InlineData("root", "$.extra")]
    public void Parse_UnknownKeyAnywhere_ReportsPath(string where, string expectedPath)
    {
        var json = PolicyTestContext.MinimalJson();
        var target = where switch
        {
            "bounds" => json["bounds"] as JsonObject,
            "base" => PolicyTestContext.Item(json, "base", 0),
            "approvalGates" => PolicyTestContext.Item(json, "approvalGates", 0),
            "condition" => PolicyTestContext.Item(json, "approvalGates", 0)["when"] as JsonObject,
            "recommendation" => PolicyTestContext.Item(json, "approvalGates", 0)["recommendations"]?[0] as JsonObject,
            _ => json
        };
        (target ?? throw new InvalidOperationException(where))["extra"] = 1;

        Errors(json).Should().ContainSingle(e => e.Path == expectedPath);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_DuplicateKey_IsRejected()
    {
        var text = PolicyTestContext.MinimalJson().ToJsonString().Replace("\"version\":\"1.0.0\"", "\"version\":\"1.0.0\",\"version\":\"2.0.0\"");

        var act = () => PolicyTestContext.Parse(text);

        act.Should().Throw<PolicyValidationException>().Which.Errors.Should().ContainSingle(e => e.Path == "$.version");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_MissingRequiredKeys_ReportsEachPath()
    {
        var json = PolicyTestContext.MinimalJson();
        json.Remove("currency");
        json.Remove("bounds");
        PolicyTestContext.Item(json, "base", 1).Remove("rate");
        PolicyTestContext.Item(json, "approvalGates", 0).Remove("when");

        Errors(json).Select(e => e.Path).Should().BeEquivalentTo(
            "$.currency", "$.bounds", "$.base[1].rate", "$.approvalGates[0].when");
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("""{ "field": "customer.age", "op": ">=", "value": 18 }""", "$.approvalGates[0].when.field")]
    [InlineData("""{ "field": "metadata.channel_code", "op": "==", "value": "A" }""", "$.approvalGates[0].when.field")]
    [InlineData("""{ "field": "risk.p", "op": ">=", "value": 0.3 }""", "$.approvalGates[0].when.field")]
    [InlineData("""{ "field": "totalPrice", "op": "=~", "value": 1 }""", "$.approvalGates[0].when.op")]
    [InlineData("""{ "field": "totalPrice", "op": "==", "value": "1000" }""", "$.approvalGates[0].when.value")]
    [InlineData("""{ "field": "customer.isGuest", "op": "==", "value": 1 }""", "$.approvalGates[0].when.value")]
    [InlineData("""{ "field": "customer.tier", "op": "==", "value": "GOLDEN" }""", "$.approvalGates[0].when.value")]
    [InlineData("""{ "field": "customer.tier", "op": "in", "value": ["GOLD", "BRONZE"] }""", "$.approvalGates[0].when.value[1]")]
    [InlineData("""{ "field": "dayOfWeek", "op": "==", "value": "friday" }""", "$.approvalGates[0].when.value")]
    [InlineData("""{ "field": "channel", "op": ">", "value": "ONLINE" }""", "$.approvalGates[0].when.op")]
    [InlineData("""{ "field": "localHour", "op": "between", "value": [17] }""", "$.approvalGates[0].when.value")]
    [InlineData("""{ "field": "localHour", "op": "between", "value": [21, 17] }""", "$.approvalGates[0].when.value")]
    [InlineData("""{ "field": "customer.tier", "op": "in", "value": [] }""", "$.approvalGates[0].when.value")]
    [InlineData("""{ "field": "customer.tier", "op": "in", "value": "GOLD" }""", "$.approvalGates[0].when.value")]
    [InlineData("""{ "field": "totalPrice", "op": ">=" }""", "$.approvalGates[0].when.value")]
    [InlineData("""{ "field": "totalPrice", "op": "exists", "value": 1 }""", "$.approvalGates[0].when")]
    [InlineData("""{ "field": "totalPrice", "op": ">=", "value": 1, "ref": "itemCount" }""", "$.approvalGates[0].when")]
    [InlineData("""{ "field": "totalPrice", "op": ">=", "ref": "customer.isGuest" }""", "$.approvalGates[0].when.ref")]
    [InlineData("""{ "field": "totalPrice", "op": "in", "ref": "itemCount" }""", "$.approvalGates[0].when.op")]
    [InlineData("""{ "field": "totalPrice", "op": ">=", "ref": "risk.p" }""", "$.approvalGates[0].when.ref")]
    [InlineData("""{ "all": [] }""", "$.approvalGates[0].when.all")]
    [InlineData("""{ "any": { "field": "totalPrice", "op": "exists" } }""", "$.approvalGates[0].when.any")]
    [InlineData("""{ "all": [ { "field": "totalPrice", "op": "exists" } ], "field": "itemCount" }""", "$.approvalGates[0].when")]
    [InlineData("""{ }""", "$.approvalGates[0].when")]
    [InlineData("""[ ]""", "$.approvalGates[0].when")]
    [InlineData("""{ "field": 5, "op": "exists" }""", "$.approvalGates[0].when.field")]
    [InlineData("""{ "any": [ { "field": "totalPrice", "op": "exists" }, { "field": "totalPrice", "op": "=~", "value": 1 } ] }""", "$.approvalGates[0].when.any[1].op")]
    [InlineData("""{ "not": { "all": [ { "field": "risk.p", "op": "exists" } ] } }""", "$.approvalGates[0].when.not.all[0].field")]
    public void Parse_InvalidCondition_ReportsPath(string condition, string expectedPath)
    {
        Errors(PolicyTestContext.WithGateCondition(condition)).Should().ContainSingle(e => e.Path == expectedPath);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_DeclaredMetadataField_IsAccepted()
    {
        var json = PolicyTestContext.WithGateCondition("""{ "field": "metadata.party_size", "op": ">=", "value": 10 }""");

        var act = () => PolicyTestContext.Parse(json, PolicyTestContext.Default(PolicyTestContext.SampleMetadataKeys));

        act.Should().NotThrow();
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void Parse_NestingDepth_LimitedToFour(int depth, bool rejected)
    {
        var condition = """{ "field": "totalPrice", "op": "exists" }""";
        for (var i = 0; i < depth; i++)
        {
            condition = $$"""{ "not": {{condition}} }""";
        }

        var act = () => PolicyTestContext.Parse(PolicyTestContext.WithGateCondition(condition));

        if (rejected)
        {
            act.Should().Throw<PolicyValidationException>().Which.Errors.Should()
                .ContainSingle(e => e.Path == "$.approvalGates[0].when.not.not.not.not");
        }
        else
        {
            act.Should().NotThrow();
        }
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_RecommendationsOnRejectGate_AreRejected()
    {
        var json = PolicyTestContext.MinimalJson();
        var gate = PolicyTestContext.Item(json, "approvalGates", 0).DeepClone().AsObject();
        gate["name"] = "reject";
        json["rejectGates"] = new JsonArray(gate);

        Errors(json).Should().ContainSingle(e => e.Path == "$.rejectGates[0].recommendations");
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("type", "\"CALL_CUSTOMER\"", "$.approvalGates[0].recommendations[0].type")]
    [InlineData("type", "\"require_approval\"", "$.approvalGates[0].recommendations[0].type")]
    [InlineData("text", "5", "$.approvalGates[0].recommendations[0].text")]
    public void Parse_InvalidRecommendation_ReportsPath(string key, string value, string expectedPath)
    {
        var json = PolicyTestContext.MinimalJson();
        var recommendation = PolicyTestContext.Item(json, "approvalGates", 0)["recommendations"]?[0] as JsonObject
            ?? throw new InvalidOperationException("Thiếu khuyến nghị mẫu.");
        recommendation[key] = JsonNode.Parse(value);

        Errors(json).Should().ContainSingle(e => e.Path == expectedPath);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_RecommendationsNotArray_ReportsPath()
    {
        var json = PolicyTestContext.MinimalJson();
        PolicyTestContext.Item(json, "approvalGates", 0)["recommendations"] = new JsonObject { ["type"] = "CALL_CUSTOMER" };

        Errors(json).Should().ContainSingle(e => e.Path == "$.approvalGates[0].recommendations");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_RecommendationNotObject_ReportsPath()
    {
        var json = PolicyTestContext.MinimalJson();
        var recommendations = PolicyTestContext.Item(json, "approvalGates", 0)["recommendations"]?.AsArray()
            ?? throw new InvalidOperationException("Thiếu khuyến nghị mẫu.");
        recommendations.Insert(0, "Gọi khách");

        Errors(json).Should().ContainSingle(e => e.Path == "$.approvalGates[0].recommendations[0]");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_UnknownAdjustmentOperation_ReportsPath()
    {
        Errors(PolicyTestContext.WithAdjustment("divide", 2m)).Should().ContainSingle(e => e.Path == "$.adjustments[0].op");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_SeveralStructuralErrors_AreAllReported()
    {
        var json = PolicyTestContext.WithGateCondition("""{ "field": "customer.age", "op": ">=", "value": 18 }""");
        PolicyTestContext.Item(json, "base", 0)["rate"] = "0.5";
        json["bounds"] = new JsonObject { ["floor"] = 0, ["ceiling"] = 1, ["step"] = "0.05" };

        Errors(json).Select(e => e.Path).Should().BeEquivalentTo(
            "$.approvalGates[0].when.field", "$.base[0].rate", "$.bounds.step");
    }
}
