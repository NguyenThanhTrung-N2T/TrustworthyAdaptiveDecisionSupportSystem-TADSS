using FluentAssertions;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using Xunit;

namespace TADSS.UnitTests.Sdk.Decisions;

/// <summary>
/// CT-05: <see cref="RiskAssessment"/> giữ miền giá trị của <c>riskAssessment</c> trên wire (tỷ lệ trong [0, 1], số đếm không âm,
/// <c>completionsToBaseRate</c> 0..50 hoặc null) và <see cref="StrategyDecision.WithRiskAssessment"/> chỉ gắn được vào quyết định <c>APPROVED</c>.
/// </summary>
public class RiskAssessmentTests
{
    private static readonly DateTimeOffset LastAdverse = new(2026, 10, 20, 11, 0, 0, TimeSpan.Zero);

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData(0.0, 0.0, 0, 0, null)]
    [InlineData(1.0, 1.0, 3, 10, 0)]
    [InlineData(0.3, 0.42, 1, 12, RiskAssessment.MaxCompletionsToBaseRate)]
    public void Constructor_ValuesWithinBounds_ExposesValues(double baseRate, double riskScore, int adverse, int settled, int? completions)
    {
        var assessment = new RiskAssessment((decimal)baseRate, (decimal)riskScore, adverse, settled, LastAdverse, completions);

        assessment.BaseDepositRate.Should().Be((decimal)baseRate);
        assessment.RiskScore.Should().Be((decimal)riskScore);
        assessment.AdverseCount.Should().Be(adverse);
        assessment.SettledCount.Should().Be(settled);
        assessment.LastAdverseAt.Should().Be(LastAdverse);
        assessment.CompletionsToBaseRate.Should().Be(completions);
    }

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData(-0.01, 0.5, 0, 0, null)]
    [InlineData(1.01, 0.5, 0, 0, null)]
    [InlineData(0.3, -0.01, 0, 0, null)]
    [InlineData(0.3, 1.01, 0, 0, null)]
    [InlineData(0.3, 0.5, -1, 0, null)]
    [InlineData(0.3, 0.5, 0, -1, null)]
    [InlineData(0.3, 0.5, 0, 0, -1)]
    [InlineData(0.3, 0.5, 0, 0, RiskAssessment.MaxCompletionsToBaseRate + 1)]
    public void Constructor_ValuesOutOfBounds_ThrowsInvariant(double baseRate, double riskScore, int adverse, int settled, int? completions)
    {
        var act = () => new RiskAssessment((decimal)baseRate, (decimal)riskScore, adverse, settled, null, completions);

        act.Should().Throw<DomainInvariantException>().Which.InvariantCode.Should().Be("INVALID_RISK_ASSESSMENT");
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void WithRiskAssessment_Approved_ReturnsCopyCarryingAssessment()
    {
        var approved = StrategyDecision.Approve(0.5m, "RISK_DEPOSIT", ["lý do"]);
        var assessment = new RiskAssessment(0.3m, 0.42m, 1, 12, LastAdverse, 4);

        var decorated = approved.WithRiskAssessment(assessment);

        decorated.Should().NotBeSameAs(approved);
        approved.RiskAssessment.Should().BeNull();
        decorated.RiskAssessment.Should().BeSameAs(assessment);
        decorated.Status.Should().Be(DecisionStatus.APPROVED);
        decorated.DepositRate.Should().Be(0.5m);
        decorated.ReasonCode.Should().Be("RISK_DEPOSIT");
        decorated.Reasons.Should().Equal("lý do");
    }

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData(DecisionStatus.NEED_APPROVAL)]
    [InlineData(DecisionStatus.REJECTED)]
    public void WithRiskAssessment_NotApproved_ThrowsInvariant(DecisionStatus status)
    {
        var decision = status == DecisionStatus.REJECTED
            ? StrategyDecision.Reject("TOO_MANY_EXPIRED", ["lý do"])
            : StrategyDecision.RequireApproval("NEEDS_REVIEW", ["lý do"], []);

        var act = () => decision.WithRiskAssessment(new RiskAssessment(0.3m, 0.42m, 1, 12, null, null));

        act.Should().Throw<DomainInvariantException>().Which.InvariantCode.Should().Be("INVALID_RISK_ASSESSMENT");
    }
}
