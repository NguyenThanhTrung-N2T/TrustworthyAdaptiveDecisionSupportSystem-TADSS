using System.Text;
using Shared.DecisionContractSDK.Decisions;
using TADSS.Application.Strategies;
using TADSS.Policy.Facts;
using TADSS.Policy.Routing;
using TADSS.UnitTests.TestDoubles;

namespace TADSS.UnitTests.TestData;

/// <summary>Dựng <see cref="RoutingDocument"/> từ JSON ngắn gọn và bộ strategy giả cho test bảng định tuyến chính sách.</summary>
internal static class PolicyRoutingTableData
{
    /// <summary>Strategy giả theo tên: <c>policy-default</c>, <c>rule-a</c>, <c>rule-b</c>, <c>arm-a</c>, <c>arm-b</c>, <c>DefaultDecisionStrategy</c>.</summary>
    public static readonly IReadOnlyDictionary<string, RegisteredStrategy> Strategies =
        new[] { "policy-default", "rule-a", "rule-b", "arm-a", "arm-b", "DefaultDecisionStrategy" }
            .ToDictionary(name => name, Fake, StringComparer.Ordinal);

    /// <summary>Đọc một file định tuyến qua bộ đọc thật; mặc định là <c>policy-default</c>.</summary>
    public static RoutingDocument Document(
        IReadOnlyList<string>? rules = null,
        string? experiment = null,
        IReadOnlyDictionary<string, FieldType>? metadataKeys = null)
    {
        var builder = new StringBuilder("""{ "schemaVersion": 1, "default": "policy-default", "rules": [""")
            .AppendJoin(',', rules ?? [])
            .Append(']');
        if (experiment is not null)
        {
            builder.Append(", \"experiment\": ").Append(experiment);
        }

        builder.Append('}');
        return RoutingDocumentParser.Parse(Encoding.UTF8.GetBytes(builder.ToString()), PolicyTestContext.Default(metadataKeys));
    }

    /// <summary>Một luật định tuyến dạng JSON.</summary>
    public static string Rule(string name, string field, string op, string valueJson, string strategy) =>
        $$"""{ "name": "{{name}}", "when": {{When(field, op, valueJson)}}, "strategy": "{{strategy}}" }""";

    /// <summary>Một nhánh thí nghiệm dạng JSON.</summary>
    public static string Arm(string name, string strategy, int rangeStart, int rangeEnd, int active) =>
        $$"""{ "name": "{{name}}", "strategy": "{{strategy}}", "rangeStart": {{rangeStart}}, "rangeEnd": {{rangeEnd}}, "active": {{active}} }""";

    /// <summary>Thí nghiệm <c>exp-1</c> (muối <c>salt-1</c>) cho mọi đơn.</summary>
    public static string Experiment(string unit, IReadOnlyList<string> arms) => ExperimentJson(unit, string.Empty, arms);

    /// <summary>Thí nghiệm <c>exp-1</c> chỉ cho đơn khớp điều kiện.</summary>
    public static string Experiment(string unit, string field, string op, string valueJson, IReadOnlyList<string> arms) =>
        ExperimentJson(unit, $", \"when\": {When(field, op, valueJson)}", arms);

    private static string ExperimentJson(string unit, string whenPart, IReadOnlyList<string> arms) =>
        $$"""{ "id": "exp-1", "salt": "salt-1", "hashVersion": "HMAC-SHA256-v1", "unit": "{{unit}}"{{whenPart}}, "arms": [{{string.Join(',', arms)}}] }""";

    private static string When(string field, string op, string valueJson) =>
        $$"""{ "field": "{{field}}", "op": "{{op}}", "value": {{valueJson}} }""";

    private static RegisteredStrategy Fake(string name) =>
        new(new DelegateStrategy((_, _, _) => Task.FromException<StrategyDecision>(new NotSupportedException()), strategyName: name), "0000000000000000");
}
