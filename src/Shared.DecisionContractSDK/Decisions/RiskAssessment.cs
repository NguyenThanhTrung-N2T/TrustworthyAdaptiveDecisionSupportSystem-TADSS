using Shared.DecisionContractSDK.Domain;

namespace Shared.DecisionContractSDK.Decisions;

/// <summary>
/// Số liệu giải thích vì sao strategy nâng mức cọc của khách (P6-88): mức nền, điểm rủi ro, số lần thiệt hại, số đơn đã kết thúc,
/// lần thiệt hại gần nhất và số lần hoàn tất thêm để cọc về mức nền. Strategy gắn vào quyết định <c>APPROVED</c> qua
/// <see cref="StrategyDecision.WithRiskAssessment"/>; runtime lưu cùng quyết định và trả ra ở phản hồi (<c>riskAssessment</c>).
/// </summary>
public sealed class RiskAssessment
{
    /// <summary>Giá trị lớn nhất của <see cref="CompletionsToBaseRate"/>; hơn mức này thì để <c>null</c>.</summary>
    public const int MaxCompletionsToBaseRate = 50;

    /// <summary>Tỷ lệ cọc nền (khi không nâng) trong <c>[0, 1]</c>.</summary>
    public decimal BaseDepositRate { get; }

    /// <summary>Điểm rủi ro (xác suất thiệt hại ước lượng) trong <c>[0, 1]</c>.</summary>
    public decimal RiskScore { get; }

    /// <summary>Số lần thiệt hại (không đến, hủy muộn...) được tính.</summary>
    public int AdverseCount { get; }

    /// <summary>Số đơn đã kết thúc được tính.</summary>
    public int SettledCount { get; }

    /// <summary>Thời điểm thiệt hại gần nhất; <c>null</c> khi request không có sự kiện có ngày.</summary>
    public DateTimeOffset? LastAdverseAt { get; }

    /// <summary>Số lần hoàn tất thêm để cọc về mức nền (0..<see cref="MaxCompletionsToBaseRate"/>); <c>null</c> khi cần nhiều hơn.</summary>
    public int? CompletionsToBaseRate { get; }

    /// <summary>Khởi tạo và kiểm tra bất biến.</summary>
    /// <param name="baseDepositRate">Tỷ lệ cọc nền trong <c>[0, 1]</c>.</param>
    /// <param name="riskScore">Điểm rủi ro trong <c>[0, 1]</c>.</param>
    /// <param name="adverseCount">Số lần thiệt hại, không âm.</param>
    /// <param name="settledCount">Số đơn đã kết thúc, không âm.</param>
    /// <param name="lastAdverseAt">Thời điểm thiệt hại gần nhất (tùy chọn).</param>
    /// <param name="completionsToBaseRate">Số lần hoàn tất thêm để về mức nền, trong <c>[0, MaxCompletionsToBaseRate]</c>, hoặc <c>null</c>.</param>
    /// <exception cref="DomainInvariantException">Khi vi phạm bất biến.</exception>
    public RiskAssessment(
        decimal baseDepositRate,
        decimal riskScore,
        int adverseCount,
        int settledCount,
        DateTimeOffset? lastAdverseAt,
        int? completionsToBaseRate)
    {
        if (baseDepositRate is < 0m or > 1m || riskScore is < 0m or > 1m)
        {
            throw new DomainInvariantException(
                "INVALID_RISK_ASSESSMENT", "BaseDepositRate and RiskScore must be between 0 and 1.", nameof(RiskAssessment));
        }

        if (adverseCount < 0 || settledCount < 0)
        {
            throw new DomainInvariantException(
                "INVALID_RISK_ASSESSMENT", "AdverseCount and SettledCount must be greater than or equal to 0.", nameof(RiskAssessment));
        }

        if (completionsToBaseRate is < 0 or > MaxCompletionsToBaseRate)
        {
            throw new DomainInvariantException(
                "INVALID_RISK_ASSESSMENT",
                $"CompletionsToBaseRate must be between 0 and {MaxCompletionsToBaseRate}, or null.",
                nameof(CompletionsToBaseRate));
        }

        BaseDepositRate = baseDepositRate;
        RiskScore = riskScore;
        AdverseCount = adverseCount;
        SettledCount = settledCount;
        LastAdverseAt = lastAdverseAt;
        CompletionsToBaseRate = completionsToBaseRate;
    }
}
