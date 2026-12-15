using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Abstractions.Persistence;
using TADSS.Application.Common;

namespace TADSS.Application.Shadow;

/// <summary>
/// So bản <c>SHADOW</c> với bản <c>PRIMARY</c> của cùng request (P6-88, plan 6D-C Mục 3.7), hàm thuần:
/// <list type="bullet">
/// <item>một trong hai bản là fallback (cọc 100 % do sự cố) ⇒ <c>not_comparable</c>; nếu không, mỗi lần một bên chậm hay lỗi sẽ ra
/// <c>lower</c> / <c>higher</c> giả và cảnh báo "strategy khác cọc thấp hơn Default" bắn sai;</item>
/// <item>khác trạng thái gốc của strategy hoặc khác trạng thái cuối ⇒ <c>status_changed</c>;</item>
/// <item>cả hai <c>APPROVED</c> ⇒ so mức cọc (<c>higher</c> / <c>equal</c> / <c>lower</c>) kèm chênh lệch SHADOW − PRIMARY;</item>
/// <item>cùng trạng thái không có cọc ⇒ <c>equal</c>, không có chênh lệch.</item>
/// </list>
/// </summary>
internal static class ShadowComparison
{
    /// <summary>Kết quả so sánh (hằng <c>ComparisonResult*</c>) và chênh lệch mức cọc nếu có.</summary>
    public static (string Result, double? DepositRateDelta) Compare(ShadowPrimarySnapshot primary, DecisionExecutionRecord shadow)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(shadow);

        if (primary.FallbackUsed || shadow.FallbackUsed)
        {
            return (TadssMetricNames.ComparisonResultNotComparable, null);
        }

        if (primary.StrategyStatus != shadow.StrategyStatus || primary.Status != shadow.Status)
        {
            return (TadssMetricNames.ComparisonResultStatusChanged, null);
        }

        if (shadow.Status != DecisionStatus.APPROVED || primary.DepositRate is not { } primaryRate || shadow.DepositRate is not { } shadowRate)
        {
            return (TadssMetricNames.ComparisonResultEqual, null);
        }

        var result = shadowRate.CompareTo(primaryRate) switch
        {
            > 0 => TadssMetricNames.ComparisonResultHigher,
            < 0 => TadssMetricNames.ComparisonResultLower,
            _ => TadssMetricNames.ComparisonResultEqual,
        };
        return (result, (double)(shadowRate - primaryRate));
    }
}
