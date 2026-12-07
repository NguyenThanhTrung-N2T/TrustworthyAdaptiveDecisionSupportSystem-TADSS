using FluentAssertions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using TADSS.Policy.Documents;
using TADSS.Policy.Engine;
using TADSS.Policy.Facts;
using TADSS.UnitTests.TestData;
using Xunit;
using static TADSS.UnitTests.TestData.PolicyDocumentFactory;

namespace TADSS.UnitTests.Policy.Engine;

/// <summary>
/// UT-16: tính chất của bộ máy trên lưới tất định (tỷ lệ cơ sở × điều chỉnh × giới hạn × request):
/// tỷ lệ luôn trong [sàn, trần], tối đa 4 chữ số thập phân, cùng đầu vào cho cùng kết quả.
/// </summary>
public class PolicyEvaluatorPropertyTests
{
    private static readonly decimal[] BaseRates = [0m, 0.2m, 0.3333m, 0.5m, 1m];

    private static readonly (AdjustmentOperation Op, decimal Value)[] AdjustmentOptions =
    [
        (AdjustmentOperation.Add, -1m), (AdjustmentOperation.Add, 0.15m), (AdjustmentOperation.Add, 1m),
        (AdjustmentOperation.Multiply, 0m), (AdjustmentOperation.Multiply, 1.2345m), (AdjustmentOperation.Multiply, 10m),
        (AdjustmentOperation.CapAt, 0.3m), (AdjustmentOperation.FloorAt, 0.7m)
    ];

    private static readonly DepositBounds[] BoundsOptions =
    [
        new(0m, 1m, null), new(0.1m, 0.9m, null), new(0m, 0.83m, 0.05m), new(0.25m, 0.25m, 0.1m), new(0m, 1m, 0.0001m)
    ];

    public static TheoryData<int> BoundsIndexes => new() { 0, 1, 2, 3, 4 };

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [MemberData(nameof(BoundsIndexes))]
    public void Decide_OverGrid_RateWithinBounds_FourDecimals_Deterministic(int boundsIndex)
    {
        var bounds = BoundsOptions[boundsIndex];
        var facts = Requests().ToArray();
        var checkedCount = 0;

        foreach (var baseRate in BaseRates)
        foreach (var first in AdjustmentOptions)
        foreach (var second in AdjustmentOptions)
        {
            var document = Document(
                baseRules: [Base("fallback", baseRate)],
                adjustments:
                [
                    Adjust("first", first.Op, first.Value, Flag(FieldCatalog.IsPeak, true)),
                    Adjust("second", second.Op, second.Value)
                ],
                bounds: bounds);

            foreach (var request in facts)
            {
                var decision = PolicyEvaluator.Decide(document, request);
                var again = PolicyEvaluator.Decide(document, request);

                decision.Status.Should().Be(DecisionStatus.APPROVED);
                var rate = decision.DepositRate.GetValueOrDefault();
                rate.Should().BeInRange(bounds.Floor, bounds.Ceiling);
                decimal.Round(rate, PolicyEvaluator.RateDecimals).Should().Be(rate);
                (again.DepositRate, again.ReasonCode).Should().Be((decision.DepositRate, decision.ReasonCode));
                again.Reasons.Should().Equal(decision.Reasons);
                checkedCount++;
            }
        }

        checkedCount.Should().Be(BaseRates.Length * AdjustmentOptions.Length * AdjustmentOptions.Length * facts.Length);
    }

    private static IEnumerable<PolicyFacts> Requests()
    {
        var context = DomainTestData.CreateContext();
        var offPeak = new DateTimeOffset(2026, 11, 20, 10, 0, 0, DomainTestData.VietnamOffset);
        foreach (var start in new[] { DomainTestData.FridayPeakStart, offPeak })
        foreach (var customer in new[] { DomainTestData.CreateGuest(), DomainTestData.CreateMember(CustomerTier.SILVER) })
        {
            yield return PolicyFacts.From(
                DomainTestData.CreateReservation(items: [DomainTestData.CreateItem(start)], customer: customer,
                    demand: new DemandSnapshot(0.9m, 2)),
                context);
        }
    }
}
