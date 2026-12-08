using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Interfaces;

namespace TADSS.UnitTests.Policy.Equivalence;

/// <summary>
/// So tương đương hai strategy trên cùng tập đầu vào theo C5: trạng thái, tỷ lệ, mã lý do, danh sách loại khuyến nghị
/// (không so câu chữ lý do). Trả các ca lệch kèm mô tả để thông báo lỗi chỉ ra đúng chỗ.
/// </summary>
internal static class PolicyEquivalence
{
    public static async Task<(int Compared, List<string> Mismatches)> CompareAsync(
        IReservationDecisionStrategy expected,
        IReservationDecisionStrategy actual,
        IEnumerable<(string Label, Reservation Reservation)> inputs,
        DecisionContext context)
    {
        var compared = 0;
        var mismatches = new List<string>();
        foreach (var (label, reservation) in inputs)
        {
            var left = await expected.EvaluateAsync(reservation, context, CancellationToken.None);
            var right = await actual.EvaluateAsync(reservation, context, CancellationToken.None);
            compared++;
            if (Key(left) != Key(right))
            {
                mismatches.Add($"{label}: C# {Key(left)} ≠ chính sách {Key(right)}");
            }
        }

        return (compared, mismatches);
    }

    private static string Key(StrategyDecision decision) =>
        $"{decision.Status}/{decision.DepositRate?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"}/{decision.ReasonCode}/"
        + string.Join(",", decision.Recommendations.Select(recommendation => recommendation.Type));
}
