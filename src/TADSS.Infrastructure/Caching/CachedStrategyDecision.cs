using System.Text.Json.Serialization;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Enums;

namespace TADSS.Infrastructure.Caching;

/// <summary>
/// Hình dạng JSON của <see cref="StrategyDecision"/> trong Redis (serialize bằng <c>TadssJson.Options</c>).
/// <see cref="StrategyDecision"/> có constructor private nên được dựng lại qua factory đúng <see cref="Status"/>,
/// nhờ đó mọi invariant được kiểm tra lại khi đọc; payload không nhất quán bị từ chối bằng ngoại lệ.
/// </summary>
internal sealed class CachedStrategyDecision
{
    /// <summary>Trạng thái quyết định (chuỗi đúng tên thành viên trên wire).</summary>
    public required DecisionStatus Status { get; init; }

    /// <summary>Tỷ lệ cọc; chỉ có khi <see cref="DecisionStatus.APPROVED"/>.</summary>
    public required decimal? DepositRate { get; init; }

    /// <summary>Mã lý do.</summary>
    public required string ReasonCode { get; init; }

    /// <summary>Lý do cho người đọc.</summary>
    public required List<string> Reasons { get; init; }

    /// <summary>Khuyến nghị kèm theo.</summary>
    public required List<CachedRecommendation> Recommendations { get; init; }

    /// <summary>
    /// Số liệu giải thích mức cọc (chỉ quyết định <c>APPROVED</c>); không ghi khi <c>null</c> nên bản ghi không có nó giống hệt định dạng cũ.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CachedRiskAssessment? RiskAssessment { get; init; }

    /// <summary>Chụp lại <paramref name="decision"/> để ghi vào Redis.</summary>
    public static CachedStrategyDecision From(StrategyDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);

        return new CachedStrategyDecision
        {
            Status = decision.Status,
            DepositRate = decision.DepositRate,
            ReasonCode = decision.ReasonCode,
            Reasons = [.. decision.Reasons],
            Recommendations = [.. decision.Recommendations.Select(item => new CachedRecommendation
            {
                Type = item.Type,
                Description = item.Description,
            })],
            RiskAssessment = decision.RiskAssessment is { } assessment ? CachedRiskAssessment.From(assessment) : null,
        };
    }

    /// <summary>
    /// Dựng lại <see cref="StrategyDecision"/> qua factory đúng trạng thái.
    /// </summary>
    /// <exception cref="InvalidDataException">Khi payload tự mâu thuẫn (tỷ lệ cọc không khớp trạng thái, khuyến nghị ngoài <c>NEED_APPROVAL</c>, <c>riskAssessment</c> ngoài <c>APPROVED</c>, phần tử null).</exception>
    /// <exception cref="Shared.DecisionContractSDK.Domain.DomainInvariantException">Khi vi phạm invariant của <see cref="StrategyDecision"/>.</exception>
    public StrategyDecision ToDecision()
    {
        if (Reasons is null || Recommendations is null)
        {
            throw new InvalidDataException("Payload thiếu reasons hoặc recommendations.");
        }

        if (Recommendations.Any(item => item is null))
        {
            throw new InvalidDataException("Recommendations chứa phần tử null.");
        }

        switch (Status)
        {
            case DecisionStatus.APPROVED:
                RequireNoRecommendations();
                var approved = StrategyDecision.Approve(
                    DepositRate ?? throw new InvalidDataException("Quyết định APPROVED thiếu depositRate."),
                    ReasonCode,
                    Reasons);
                return RiskAssessment is { } assessment ? approved.WithRiskAssessment(assessment.ToAssessment()) : approved;

            case DecisionStatus.NEED_APPROVAL:
                RequireNoDepositRate();
                RequireNoRiskAssessment();
                return StrategyDecision.RequireApproval(
                    ReasonCode,
                    Reasons,
                    [.. Recommendations.Select(item => new DecisionRecommendation(item.Type, item.Description))]);

            case DecisionStatus.REJECTED:
                RequireNoDepositRate();
                RequireNoRiskAssessment();
                RequireNoRecommendations();
                return StrategyDecision.Reject(ReasonCode, Reasons);

            default:
                throw new InvalidDataException($"Trạng thái '{Status}' không được hỗ trợ.");
        }
    }

    private void RequireNoDepositRate()
    {
        if (DepositRate is not null)
        {
            throw new InvalidDataException($"Quyết định {Status} không được có depositRate.");
        }
    }

    private void RequireNoRiskAssessment()
    {
        if (RiskAssessment is not null)
        {
            throw new InvalidDataException($"Quyết định {Status} không được có riskAssessment.");
        }
    }

    private void RequireNoRecommendations()
    {
        if (Recommendations.Count > 0)
        {
            throw new InvalidDataException($"Quyết định {Status} không được có recommendations.");
        }
    }
}
