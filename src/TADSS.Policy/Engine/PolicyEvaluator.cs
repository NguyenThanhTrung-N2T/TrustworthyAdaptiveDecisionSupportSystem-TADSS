using Shared.DecisionContractSDK.Decisions;
using TADSS.Policy.Conditions;
using TADSS.Policy.Documents;
using TADSS.Policy.Facts;

namespace TADSS.Policy.Engine;

/// <summary>
/// Ra quyết định từ một chính sách đã kiểm (C1, đợt A chưa có rủi ro): cổng từ chối, rồi cổng duyệt (mỗi nhóm luật khớp đầu tiên thắng);
/// không khớp cổng nào thì lấy luật cơ sở khớp đầu tiên, áp lần lượt mọi điều chỉnh khớp, làm tròn lên theo bước, chặn trong
/// [sàn, trần] và làm tròn 4 chữ số thập phân. Hàm thuần, tất định.
/// </summary>
public static class PolicyEvaluator
{
    /// <summary>Số chữ số thập phân tối đa của tỷ lệ cọc (composer của runtime đòi hỏi).</summary>
    public const int RateDecimals = 4;

    /// <summary>Quyết định cho một request.</summary>
    /// <param name="document">Chính sách đã qua bộ kiểm.</param>
    /// <param name="facts">Các trường của request.</param>
    public static StrategyDecision Decide(PolicyDocument document, PolicyFacts facts)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(facts);

        var reject = document.RejectGates.FirstOrDefault(gate => ConditionEvaluator.Evaluate(gate.When, facts));
        if (reject is not null)
        {
            return StrategyDecision.Reject(reject.ReasonCode, [ReasonTemplate.Render(reject.Reason, facts)]);
        }

        var approval = document.ApprovalGates.FirstOrDefault(gate => ConditionEvaluator.Evaluate(gate.When, facts));
        if (approval is not null)
        {
            return StrategyDecision.RequireApproval(
                approval.ReasonCode,
                [ReasonTemplate.Render(approval.Reason, facts)],
                approval.Recommendations
                    .Select(spec => new DecisionRecommendation(spec.Type, ReasonTemplate.Render(spec.Text, facts)))
                    .ToArray());
        }

        var baseRule = document.Base.First(rule => rule.When is null || ConditionEvaluator.Evaluate(rule.When, facts));
        var rate = baseRule.Rate;
        var reasonCode = baseRule.ReasonCode;
        var reasons = new List<string> { ReasonTemplate.Render(baseRule.Reason, facts) };

        foreach (var adjustment in document.Adjustments.Where(adjustment => ConditionEvaluator.Evaluate(adjustment.When, facts)))
        {
            var next = Apply(adjustment, rate);

            // Mã của quyết định là mã của điều chỉnh cuối cùng thật sự làm đổi tỷ lệ (Default chỉ ghi OFF_PEAK_DEPOSIT khi đã giảm).
            if (next != rate)
            {
                reasonCode = adjustment.ReasonCode;
                reasons.Add(ReasonTemplate.Render(adjustment.Reason, facts));
            }

            rate = next;
        }

        return StrategyDecision.Approve(Bound(rate, document.Bounds), reasonCode, reasons);
    }

    private static decimal Apply(Adjustment adjustment, decimal rate) => adjustment.Op switch
    {
        AdjustmentOperation.Add => rate + adjustment.Value,
        AdjustmentOperation.Multiply => rate * adjustment.Value,
        AdjustmentOperation.CapAt => Math.Min(rate, adjustment.Value),
        AdjustmentOperation.FloorAt => Math.Max(rate, adjustment.Value),
        _ => throw new ArgumentOutOfRangeException(nameof(adjustment), adjustment.Op, "Phép điều chỉnh không hỗ trợ.")
    };

    // Làm tròn lên theo bước rồi mới chặn: trần là giới hạn tuyệt đối kể cả khi bước đẩy vượt trần.
    private static decimal Bound(decimal rate, DepositBounds bounds)
    {
        if (bounds.Step is { } step)
        {
            rate = Math.Ceiling(rate / step) * step;
        }

        rate = Math.Clamp(rate, bounds.Floor, bounds.Ceiling);
        return Math.Round(rate, RateDecimals, MidpointRounding.AwayFromZero);
    }
}
