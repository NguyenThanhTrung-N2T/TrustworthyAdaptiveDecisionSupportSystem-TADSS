using System.Text;
using FluentAssertions;
using TADSS.Policy.Conditions;
using TADSS.Policy.Routing;
using TADSS.Policy.Validation;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Policy.Routing;

/// <summary>UT-16: bộ đọc <c>routing.json</c> (luật, thí nghiệm, khóa lạ, điều kiện).</summary>
public class RoutingDocumentParserTests
{
    private const string Experiment = """
        { "schemaVersion": 1, "default": "smashcourt-default",
          "experiment": { "id": "deposit-ab", "salt": "s1", "hashVersion": "HMAC-SHA256-v1", "unit": "customer",
            "when": { "field": "channel", "op": "==", "value": "ONLINE" },
            "arms": [ { "name": "candidate", "strategy": "smashcourt-mock", "rangeStart": 0, "rangeEnd": 5000, "active": 1000 } ] } }
        """;

    private static RoutingDocument Parse(string json) =>
        RoutingDocumentParser.Parse(Encoding.UTF8.GetBytes(json), PolicyTestContext.Default());

    private static IReadOnlyList<PolicyValidationError> Errors(string json) =>
        FluentActions.Invoking(() => Parse(json)).Should().Throw<PolicyValidationException>().Which.Errors;

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_ShippedRouting_RoutesOtherCurrenciesToCSharpDefault()
    {
        var routing = Parse(PolicySourceFactory.ShippedText("routing.json"));

        routing.Default.Should().Be("smashcourt-default");
        routing.Experiment.Should().BeNull();
        var rule = routing.Rules.Should().ContainSingle().Subject;
        rule.Strategy.Should().Be("DefaultDecisionStrategy");
        rule.When.Should().BeOfType<CompareCondition>().Which.Should().BeEquivalentTo(new { Field = "currency", Op = CompareOperator.Ne });
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_Experiment_BuildsArmsAndCondition()
    {
        var experiment = Parse(Experiment).Experiment ?? throw new InvalidOperationException("Thiếu thí nghiệm.");

        experiment.Unit.Should().Be(ExperimentUnit.Customer);
        experiment.When.Should().BeOfType<CompareCondition>();
        experiment.Arms.Should().Equal(new ExperimentArm("candidate", "smashcourt-mock", 0, 5000, 1000));
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("\"hashVersion\": \"HMAC-SHA256-v1\"", "\"hashVersion\": \"MD5\"", "$.experiment.hashVersion")]
    [InlineData("\"unit\": \"customer\"", "\"unit\": \"branch\"", "$.experiment.unit")]
    [InlineData("\"rangeEnd\": 5000", "\"rangeEnd\": \"5000\"", "$.experiment.arms[0].rangeEnd")]
    [InlineData("\"field\": \"channel\"", "\"field\": \"risk.p\"", "$.experiment.when.field")]
    [InlineData("\"salt\": \"s1\",", "\"salt\": \"s1\", \"risk\": 1,", "$.experiment.risk")]
    [InlineData("\"default\": \"smashcourt-default\",", "", "$.default")]
    public void Parse_InvalidExperimentOrRoot_ReportsPath(string from, string to, string expectedPath)
    {
        Errors(Experiment.Replace(from, to)).Should().ContainSingle(e => e.Path == expectedPath);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Parse_EmptyArms_IsRejected()
    {
        var json = Experiment[..Experiment.IndexOf("\"arms\"", StringComparison.Ordinal)] + "\"arms\": [] } }";

        Errors(json).Should().ContainSingle(e => e.Path == "$.experiment.arms");
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("""{ "schemaVersion": 1, "default": "a", "rules": [ { "name": "r", "strategy": "b" } ] }""", "$.rules[0].when")]
    [InlineData("""{ "schemaVersion": 1, "default": "a", "rules": [ { "name": "r", "when": { "field": "x.y", "op": "exists" }, "strategy": "b" } ] }""", "$.rules[0].when.field")]
    [InlineData("""{ "schemaVersion": 2, "default": "a" }""", "$.schemaVersion")]
    [InlineData("""{ "schemaVersion": 1, "default": "a", "extra": true }""", "$.extra")]
    public void Parse_InvalidRules_ReportsPath(string json, string expectedPath)
    {
        Errors(json).Should().ContainSingle(e => e.Path == expectedPath);
    }

    /// <summary>File hỏng hoặc sai dạng ở từng cấp (gốc, mảng luật, phần tử luật, thí nghiệm, nhánh): báo lỗi có đường dẫn thay vì ném lỗi lạ.</summary>
    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("""{ "schemaVersion": 1, "default": """, "$")]
    [InlineData("""[ { "schemaVersion": 1, "default": "a" } ]""", "$")]
    [InlineData("""{ "schemaVersion": 1, "default": "a", "rules": { "name": "r" } }""", "$.rules")]
    [InlineData("""{ "schemaVersion": 1, "default": "a", "rules": [ "r" ] }""", "$.rules[0]")]
    [InlineData("""{ "schemaVersion": 1, "default": "a", "experiment": "deposit-ab" }""", "$.experiment")]
    public void Parse_MalformedStructure_ReportsPath(string json, string expectedPath)
    {
        Errors(json).Should().ContainSingle(e => e.Path == expectedPath);
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("\"unit\": \"customer\"", "\"unit\": 1", "$.experiment.unit")]
    [InlineData("\"arms\": [ {", "\"arms\": [ 1, {", "$.experiment.arms[0]")]
    [InlineData("\"arms\": [", "\"arms\": 1, \"x\": [", "$.experiment.arms")]
    public void Parse_MalformedExperiment_ReportsPath(string from, string to, string expectedPath)
    {
        Errors(Experiment.Replace(from, to)).Should().ContainSingle(e => e.Path == expectedPath);
    }
}
