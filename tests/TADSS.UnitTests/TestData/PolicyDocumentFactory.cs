using TADSS.Policy.Conditions;
using TADSS.Policy.Documents;
using TADSS.Policy.Facts;

namespace TADSS.UnitTests.TestData;

/// <summary>Dựng chính sách bằng record (không qua JSON) cho test bộ máy quyết định.</summary>
internal static class PolicyDocumentFactory
{
    /// <summary>Luôn đúng: <c>totalPrice exists</c>.</summary>
    public static Condition Always { get; } = new CompareCondition(FieldCatalog.TotalPrice, CompareOperator.Exists, [], null);

    /// <summary>Luôn sai: <c>not(totalPrice exists)</c>.</summary>
    public static Condition Never { get; } = new NotCondition(Always);

    /// <summary>So một trường số với hằng.</summary>
    public static Condition Number(string field, CompareOperator op, decimal value) =>
        new CompareCondition(field, op, [FieldValue.Of(value)], null);

    /// <summary>So một trường đúng / sai với hằng.</summary>
    public static Condition Flag(string field, bool value) =>
        new CompareCondition(field, CompareOperator.Eq, [FieldValue.Of(value)], null);

    /// <summary>Cổng có điều kiện cho trước.</summary>
    public static GateRule Gate(string name, Condition when, string reasonCode, string reason = "Lý do.", params RecommendationSpec[] recommendations) =>
        new(name, when, reasonCode, reason, recommendations);

    /// <summary>Luật cơ sở.</summary>
    public static BaseRule Base(string name, decimal rate, Condition? when = null, string reasonCode = "TIER_DEPOSIT", string reason = "Cơ sở.") =>
        new(name, when, rate, reasonCode, reason);

    /// <summary>Điều chỉnh.</summary>
    public static Adjustment Adjust(string name, AdjustmentOperation op, decimal value, Condition? when = null,
        string reasonCode = "OFF_PEAK_DEPOSIT", string reason = "Điều chỉnh.") =>
        new(name, when ?? Always, op, value, reasonCode, reason);

    /// <summary>Chính sách VND; mặc định một luật cơ sở 50 %, giới hạn [0, 1].</summary>
    public static PolicyDocument Document(
        IReadOnlyList<GateRule>? rejectGates = null,
        IReadOnlyList<GateRule>? approvalGates = null,
        IReadOnlyList<BaseRule>? baseRules = null,
        IReadOnlyList<Adjustment>? adjustments = null,
        DepositBounds? bounds = null) =>
        new(1, "test-policy", "1.0.0", "VND",
            rejectGates ?? [], approvalGates ?? [], baseRules ?? [Base("fallback", 0.5m)], adjustments ?? [],
            bounds ?? new DepositBounds(0m, 1m, null));
}
