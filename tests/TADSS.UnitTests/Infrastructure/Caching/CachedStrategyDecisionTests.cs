using System.Text.Json;
using FluentAssertions;
using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Enums;
using TADSS.Infrastructure.Caching;
using Xunit;

namespace TADSS.UnitTests.Infrastructure.Caching;

/// <summary>
/// CT-05: bản ghi cache Redis (<see cref="CachedStrategyDecision"/>) giữ <c>riskAssessment</c> qua một vòng ghi/đọc; quyết định không có số liệu
/// ghi đúng định dạng cũ (không có khóa <c>riskAssessment</c>) nên entry ghi trước v3 vẫn đọc được; entry hỏng (số liệu trên quyết định
/// không phải <c>APPROVED</c>) bị từ chối như mọi entry hỏng khác.
/// </summary>
public class CachedStrategyDecisionTests
{
    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void RoundTrip_ApprovedWithAssessment_PreservesAssessment()
    {
        var assessment = new RiskAssessment(0.3m, 0.42m, 2, 14, new DateTimeOffset(2026, 10, 20, 18, 0, 0, TimeSpan.FromHours(7)), null);
        var decision = StrategyDecision.Approve(0.6m, "RISK_DEPOSIT", ["lý do"]).WithRiskAssessment(assessment);

        var restored = RoundTrip(decision);

        var actual = restored.RiskAssessment ?? throw new InvalidOperationException("Thiếu riskAssessment sau khi đọc lại.");
        actual.Should().BeEquivalentTo(assessment);
        restored.DepositRate.Should().Be(0.6m);
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void Serialize_WithoutAssessment_OmitsKeyAndReadsPreV3Entry()
    {
        var decision = StrategyDecision.Approve(0.5m, "TIER_DEPOSIT", ["lý do"]);

        var json = JsonSerializer.Serialize(CachedStrategyDecision.From(decision), TadssJson.Options);

        json.Should().NotContain("riskAssessment");
        RoundTrip(decision).RiskAssessment.Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void ToDecision_AssessmentOnNeedApproval_ThrowsInvalidData()
    {
        const string json = """
            {"status":"NEED_APPROVAL","depositRate":null,"reasonCode":"HIGH_VALUE_REVIEW","reasons":["lý do"],"recommendations":[],
             "riskAssessment":{"baseDepositRate":0.3,"riskScore":0.4,"adverseCount":1,"settledCount":3,"lastAdverseAt":null,"completionsToBaseRate":2}}
            """;
        var cached = JsonSerializer.Deserialize<CachedStrategyDecision>(json, TadssJson.Options)
            ?? throw new InvalidOperationException("Deserialize trả null.");

        var act = () => cached.ToDecision();

        act.Should().Throw<InvalidDataException>();
        cached.Status.Should().Be(DecisionStatus.NEED_APPROVAL);
    }

    private static StrategyDecision RoundTrip(StrategyDecision decision)
    {
        var json = JsonSerializer.Serialize(CachedStrategyDecision.From(decision), TadssJson.Options);
        var cached = JsonSerializer.Deserialize<CachedStrategyDecision>(json, TadssJson.Options)
            ?? throw new InvalidOperationException("Deserialize trả null.");
        return cached.ToDecision();
    }
}
