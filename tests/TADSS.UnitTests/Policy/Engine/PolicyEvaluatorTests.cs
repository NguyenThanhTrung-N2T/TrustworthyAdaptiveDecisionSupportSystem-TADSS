using FluentAssertions;
using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.Enums;
using TADSS.Policy;
using TADSS.Policy.Conditions;
using TADSS.Policy.Documents;
using TADSS.Policy.Engine;
using TADSS.Policy.Facts;
using TADSS.UnitTests.TestData;
using Xunit;
using static TADSS.UnitTests.TestData.PolicyDocumentFactory;

namespace TADSS.UnitTests.Policy.Engine;

/// <summary>UT-16: thứ tự luật (C1), điều chỉnh, bước, giới hạn và lý do của bộ máy quyết định.</summary>
public class PolicyEvaluatorTests
{
    private static PolicyFacts Facts(decimal totalPrice = 3_000_000m, bool isGuest = false) =>
        PolicyFacts.From(
            DomainTestData.CreateReservation(
                totalPrice: totalPrice,
                customer: isGuest ? DomainTestData.CreateGuest() : DomainTestData.CreateMember()),
            DomainTestData.CreateContext());

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Decide_RejectGate_WinsOverApprovalGate()
    {
        var document = Document(
            rejectGates: [Gate("reject", Always, PolicyReasonCodes.RepeatedPaymentExpiry)],
            approvalGates: [Gate("approve", Always, ReasonCodes.HighValueReview)]);

        var decision = PolicyEvaluator.Decide(document, Facts());

        decision.Status.Should().Be(DecisionStatus.REJECTED);
        decision.ReasonCode.Should().Be(PolicyReasonCodes.RepeatedPaymentExpiry);
        decision.DepositRate.Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Decide_FirstMatchingApprovalGate_Wins_WithRenderedRecommendations()
    {
        var document = Document(
            rejectGates: [Gate("reject", Never, PolicyReasonCodes.RepeatedPaymentExpiry)],
            approvalGates:
            [
                Gate("skipped", Never, ReasonCodes.NoShowHistoryReview),
                Gate("high-value", Number(FieldCatalog.TotalPrice, CompareOperator.Ge, 2_000_000m), ReasonCodes.HighValueReview,
                    "Đơn {totalPrice} {currency}.",
                    new RecommendationSpec(RecommendationType.REQUIRE_APPROVAL, "Duyệt đơn {totalPrice}."),
                    new RecommendationSpec(RecommendationType.ALTERNATIVE_SLOT, "Gợi ý giờ khác.")),
                Gate("also-matches", Always, ReasonCodes.NoShowHistoryReview)
            ]);

        var decision = PolicyEvaluator.Decide(document, Facts());

        decision.Status.Should().Be(DecisionStatus.NEED_APPROVAL);
        decision.ReasonCode.Should().Be(ReasonCodes.HighValueReview);
        decision.Reasons.Should().Equal("Đơn 3,000,000 VND.");
        decision.Recommendations.Select(r => (r.Type, r.Description)).Should().Equal(
            (RecommendationType.REQUIRE_APPROVAL, "Duyệt đơn 3,000,000."),
            (RecommendationType.ALTERNATIVE_SLOT, "Gợi ý giờ khác."));
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(true, 0.5)]
    [InlineData(false, 0.3)]
    public void Decide_BaseRules_FirstMatchWins_LastCatchesRest(bool isGuest, double expected)
    {
        var document = Document(baseRules:
        [
            Base("guest", 0.5m, Flag(FieldCatalog.CustomerIsGuest, true)),
            Base("also-guest", 0.9m, Flag(FieldCatalog.CustomerIsGuest, true)),
            Base("fallback", 0.3m)
        ]);

        var decision = PolicyEvaluator.Decide(document, Facts(isGuest: isGuest));

        decision.Status.Should().Be(DecisionStatus.APPROVED);
        decision.DepositRate.Should().Be((decimal)expected);
        decision.ReasonCode.Should().Be(ReasonCodes.TierDeposit);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Decide_CapAtThatDoesNotLower_KeepsBaseReasonCode()
    {
        var document = Document(baseRules: [Base("fallback", 0.2m)], adjustments: [Adjust("off-peak", AdjustmentOperation.CapAt, 0.3m)]);

        var decision = PolicyEvaluator.Decide(document, Facts());

        decision.DepositRate.Should().Be(0.2m);
        decision.ReasonCode.Should().Be(ReasonCodes.TierDeposit);
        decision.Reasons.Should().HaveCount(1);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Decide_CapAtThatLowers_UsesAdjustmentReasonCodeAndAddsReason()
    {
        var document = Document(adjustments: [Adjust("off-peak", AdjustmentOperation.CapAt, 0.3m, reason: "Giảm còn 30%.")]);

        var decision = PolicyEvaluator.Decide(document, Facts());

        decision.DepositRate.Should().Be(0.3m);
        decision.ReasonCode.Should().Be(ReasonCodes.OffPeakDeposit);
        decision.Reasons.Should().Equal("Cơ sở.", "Giảm còn 30%.");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Decide_SeveralAdjustments_ApplyInDeclaredOrder_LastChangingCodeWins()
    {
        // 0,5 + 0,2 = 0,7 ⇒ × 0,5 = 0,35 ⇒ floorAt 0,3 khớp nhưng không đổi tỷ lệ; capAt 0 không khớp ⇒ mã của multiply.
        var document = Document(adjustments:
        [
            Adjust("add", AdjustmentOperation.Add, 0.2m, reasonCode: ReasonCodes.PeakHourDeposit),
            Adjust("half", AdjustmentOperation.Multiply, 0.5m, reasonCode: ReasonCodes.OffPeakDeposit),
            Adjust("floor", AdjustmentOperation.FloorAt, 0.3m, reasonCode: ReasonCodes.HighValueReview),
            Adjust("never", AdjustmentOperation.CapAt, 0m, when: Never, reasonCode: ReasonCodes.NoShowHistoryReview)
        ]);

        var decision = PolicyEvaluator.Decide(document, Facts());

        decision.DepositRate.Should().Be(0.35m);
        decision.ReasonCode.Should().Be(ReasonCodes.OffPeakDeposit);
        decision.Reasons.Should().HaveCount(3);
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(0.82, 0.0, 0.83, 0.05, 0.83)]
    [InlineData(0.81, 0.0, 1.0, 0.05, 0.85)]
    [InlineData(0.80, 0.0, 1.0, 0.05, 0.80)]
    [InlineData(0.0, 0.1, 1.0, null, 0.1)]
    [InlineData(1.0, 0.0, 0.6, null, 0.6)]
    [InlineData(0.0, 0.0, 1.0, 0.05, 0.0)]
    public void Decide_StepRoundsUpThenBoundsClamp(double baseRate, double floor, double ceiling, double? step, double expected)
    {
        var document = Document(
            baseRules: [Base("fallback", (decimal)baseRate)],
            bounds: new DepositBounds((decimal)floor, (decimal)ceiling, step is { } s ? (decimal)s : null));

        PolicyEvaluator.Decide(document, Facts()).DepositRate.Should().Be((decimal)expected);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Decide_RateRoundedToFourDecimals()
    {
        var document = Document(baseRules: [Base("fallback", 0.3m)], adjustments: [Adjust("x", AdjustmentOperation.Multiply, 1.1111m)]);

        PolicyEvaluator.Decide(document, Facts()).DepositRate.Should().Be(0.3333m);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Decide_AddBelowZero_ClampedToFloor()
    {
        var document = Document(baseRules: [Base("fallback", 0.2m)], adjustments: [Adjust("x", AdjustmentOperation.Add, -0.5m)]);

        PolicyEvaluator.Decide(document, Facts()).DepositRate.Should().Be(0m);
    }
}
