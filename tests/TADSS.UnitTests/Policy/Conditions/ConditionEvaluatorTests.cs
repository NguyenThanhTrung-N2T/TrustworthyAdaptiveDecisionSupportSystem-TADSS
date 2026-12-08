using FluentAssertions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using TADSS.Policy.Conditions;
using TADSS.Policy.Facts;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Policy.Conditions;

/// <summary>UT-16: ngữ nghĩa của bộ đánh giá điều kiện (toán tử, null, so hai trường, tổ hợp logic).</summary>
public class ConditionEvaluatorTests
{
    private static PolicyFacts Facts(
        decimal price = 500_000m,
        CustomerHistory? history = null,
        DemandSnapshot? demand = null,
        CustomerTier tier = CustomerTier.GOLD) =>
        PolicyFacts.From(
            DomainTestData.CreateReservation(
                totalPrice: price,
                customer: DomainTestData.CreateMember(tier, history ?? DomainTestData.CreateHistory()),
                demand: demand),
            DomainTestData.CreateContext());

    private static CompareCondition Price(CompareOperator op, params decimal[] values) =>
        new(FieldCatalog.TotalPrice, op, values.Select(FieldValue.Of).ToArray(), null);

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(CompareOperator.Ge, 2_000_000, 2_000_000, true)]
    [InlineData(CompareOperator.Ge, 2_000_000, 1_999_999, false)]
    [InlineData(CompareOperator.Gt, 2_000_000, 2_000_000, false)]
    [InlineData(CompareOperator.Gt, 2_000_000, 2_000_001, true)]
    [InlineData(CompareOperator.Lt, 100, 99, true)]
    [InlineData(CompareOperator.Lt, 100, 100, false)]
    [InlineData(CompareOperator.Le, 100, 100, true)]
    [InlineData(CompareOperator.Le, 100, 101, false)]
    [InlineData(CompareOperator.Eq, 100, 100, true)]
    [InlineData(CompareOperator.Eq, 100, 101, false)]
    [InlineData(CompareOperator.Ne, 100, 101, true)]
    [InlineData(CompareOperator.Ne, 100, 100, false)]
    public void Evaluate_NumberComparison_MatchesOperator(CompareOperator op, int limit, int price, bool expected)
    {
        ConditionEvaluator.Evaluate(Price(op, limit), Facts(price: price)).Should().Be(expected);
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(100, false)]
    [InlineData(200, true)]
    [InlineData(250, true)]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void Evaluate_Between_IncludesBothEnds(int price, bool expected)
    {
        ConditionEvaluator.Evaluate(Price(CompareOperator.Between, 200m, 300m), Facts(price: price)).Should().Be(expected);
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(CustomerTier.SILVER, true)]
    [InlineData(CustomerTier.GOLD, true)]
    [InlineData(CustomerTier.DIAMOND, false)]
    public void Evaluate_InAndNotIn_OnTextField_AreComplements(CustomerTier tier, bool expectedIn)
    {
        FieldValue[] values = [FieldValue.Of("SILVER"), FieldValue.Of("GOLD")];
        var facts = Facts(tier: tier);

        ConditionEvaluator.Evaluate(new CompareCondition(FieldCatalog.CustomerTier, CompareOperator.In, values, null), facts)
            .Should().Be(expectedIn);
        ConditionEvaluator.Evaluate(new CompareCondition(FieldCatalog.CustomerTier, CompareOperator.NotIn, values, null), facts)
            .Should().Be(!expectedIn);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Evaluate_BoolAndText_SupportEqAndNe_RejectOrdering()
    {
        var facts = Facts();
        var isPeak = new CompareCondition(FieldCatalog.IsPeak, CompareOperator.Eq, [FieldValue.Of(true)], null);
        var notOnline = new CompareCondition(FieldCatalog.Channel, CompareOperator.Ne, [FieldValue.Of("ONLINE")], null);
        var orderedText = new CompareCondition(FieldCatalog.Channel, CompareOperator.Gt, [FieldValue.Of("A")], null);

        ConditionEvaluator.Evaluate(isPeak, facts).Should().BeTrue();
        ConditionEvaluator.Evaluate(notOnline, facts).Should().BeFalse();
        ConditionEvaluator.Evaluate(orderedText, facts).Should().BeFalse("toán tử thứ tự không áp cho chuỗi (bộ kiểm đã chặn)");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Evaluate_NullDemand_EveryComparisonIsFalse_ExistsIsFalse()
    {
        var facts = Facts(demand: null);
        var field = FieldCatalog.DemandOccupancyRate;

        ConditionEvaluator.Evaluate(new CompareCondition(field, CompareOperator.Ge, [FieldValue.Of(0m)], null), facts).Should().BeFalse();
        ConditionEvaluator.Evaluate(new CompareCondition(field, CompareOperator.Ne, [FieldValue.Of(0m)], null), facts).Should().BeFalse();
        ConditionEvaluator.Evaluate(new CompareCondition(field, CompareOperator.NotIn, [FieldValue.Of(0m)], null), facts).Should().BeFalse();
        ConditionEvaluator.Evaluate(new CompareCondition(field, CompareOperator.Exists, [], null), facts).Should().BeFalse();
        ConditionEvaluator.Evaluate(new NotCondition(new CompareCondition(field, CompareOperator.Ge, [FieldValue.Of(0m)], null)), facts)
            .Should().BeTrue("phủ định của một so sánh với null là đúng");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Evaluate_PresentDemand_ExistsIsTrue()
    {
        var facts = Facts(demand: new DemandSnapshot(0.9m, 0));

        ConditionEvaluator.Evaluate(new CompareCondition(FieldCatalog.DemandOccupancyRate, CompareOperator.Exists, [], null), facts)
            .Should().BeTrue();
        ConditionEvaluator.Evaluate(new CompareCondition(FieldCatalog.DemandOccupancyRate, CompareOperator.Ge, [FieldValue.Of(0.9m)], null), facts)
            .Should().BeTrue();
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(3, 6, true)]
    [InlineData(6, 6, false)]
    [InlineData(7, 6, false)]
    public void Evaluate_RefComparison_ComparesTwoFields(int completed, int paymentExpired, bool expected)
    {
        var facts = Facts(history: DomainTestData.CreateHistory(completedCount: completed, paymentExpiredCount: paymentExpired));
        var condition = new CompareCondition(
            FieldCatalog.HistoryPaymentExpiredCount, CompareOperator.Gt, [], FieldCatalog.HistoryCompletedCount);

        ConditionEvaluator.Evaluate(condition, facts).Should().Be(expected);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Evaluate_RefComparisonWithNullRightField_IsFalse()
    {
        var condition = new CompareCondition(FieldCatalog.TotalPrice, CompareOperator.Ge, [], FieldCatalog.DemandWaitlistCount);

        ConditionEvaluator.Evaluate(condition, Facts(demand: null)).Should().BeFalse();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Evaluate_AllAnyNot_ComposeAsBooleanLogic()
    {
        var facts = Facts(price: 3_000_000m, history: DomainTestData.CreateHistory(noShowCount: 1));
        var high = Price(CompareOperator.Ge, 2_000_000m);
        var noShow = new CompareCondition(FieldCatalog.HistoryNoShowCount, CompareOperator.Ge, [FieldValue.Of(2m)], null);

        ConditionEvaluator.Evaluate(new AllCondition([high, noShow]), facts).Should().BeFalse();
        ConditionEvaluator.Evaluate(new AllCondition([high, new NotCondition(noShow)]), facts).Should().BeTrue();
        ConditionEvaluator.Evaluate(new AnyCondition([high, noShow]), facts).Should().BeTrue();
        ConditionEvaluator.Evaluate(new AnyCondition([noShow, new NotCondition(high)]), facts).Should().BeFalse();
        ConditionEvaluator.Evaluate(new NotCondition(noShow), facts).Should().BeTrue();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Evaluate_UnknownField_Throws()
    {
        var condition = new CompareCondition("customer.age", CompareOperator.Ge, [FieldValue.Of(18m)], null);

        FluentActions.Invoking(() => ConditionEvaluator.Evaluate(condition, Facts())).Should().Throw<ArgumentException>();
    }
}
