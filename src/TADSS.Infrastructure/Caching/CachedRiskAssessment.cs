using Shared.DecisionContractSDK.Decisions;

namespace TADSS.Infrastructure.Caching;

/// <summary>Hình dạng JSON của <see cref="RiskAssessment"/> trong Redis; dựng lại qua constructor nên bất biến được kiểm lại khi đọc.</summary>
internal sealed class CachedRiskAssessment
{
    /// <summary>Tỷ lệ cọc nền.</summary>
    public required decimal BaseDepositRate { get; init; }

    /// <summary>Điểm rủi ro.</summary>
    public required decimal RiskScore { get; init; }

    /// <summary>Số lần thiệt hại.</summary>
    public required int AdverseCount { get; init; }

    /// <summary>Số đơn đã kết thúc.</summary>
    public required int SettledCount { get; init; }

    /// <summary>Thời điểm thiệt hại gần nhất.</summary>
    public required DateTimeOffset? LastAdverseAt { get; init; }

    /// <summary>Số lần hoàn tất thêm để về mức nền.</summary>
    public required int? CompletionsToBaseRate { get; init; }

    /// <summary>Chụp lại <paramref name="assessment"/> để ghi vào Redis.</summary>
    public static CachedRiskAssessment From(RiskAssessment assessment) => new()
    {
        BaseDepositRate = assessment.BaseDepositRate,
        RiskScore = assessment.RiskScore,
        AdverseCount = assessment.AdverseCount,
        SettledCount = assessment.SettledCount,
        LastAdverseAt = assessment.LastAdverseAt,
        CompletionsToBaseRate = assessment.CompletionsToBaseRate,
    };

    /// <summary>Dựng lại <see cref="RiskAssessment"/>.</summary>
    /// <exception cref="Shared.DecisionContractSDK.Domain.DomainInvariantException">Khi payload vi phạm bất biến.</exception>
    public RiskAssessment ToAssessment() =>
        new(BaseDepositRate, RiskScore, AdverseCount, SettledCount, LastAdverseAt, CompletionsToBaseRate);
}
