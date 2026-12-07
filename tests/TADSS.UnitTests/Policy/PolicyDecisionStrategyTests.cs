using FluentAssertions;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Enums;
using TADSS.Policy;
using TADSS.Policy.Conditions;
using TADSS.Policy.Facts;
using TADSS.UnitTests.TestData;
using Xunit;
using static TADSS.UnitTests.TestData.PolicyDocumentFactory;

namespace TADSS.UnitTests.Policy;

/// <summary>UT-16: strategy chạy file chính sách (định danh, cache tắt, khác tiền tệ, metadata khai báo).</summary>
public class PolicyDecisionStrategyTests
{
    private static readonly IReadOnlyDictionary<string, FieldType> NoMetadata = new Dictionary<string, FieldType>();

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Identity_ComesFromDocument_AndCacheIsDisabled()
    {
        var strategy = new PolicyDecisionStrategy(Document(), NoMetadata);

        strategy.StrategyName.Should().Be("test-policy");
        strategy.StrategyVersion.Should().Be("1.0.0");
        strategy.CachePolicy.Should().BeSameAs(StrategyCachePolicy.Disabled);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task EvaluateAsync_OtherCurrency_ReturnsFullDepositPolicyNotApplicable()
    {
        var strategy = new PolicyDecisionStrategy(Document(approvalGates: [Gate("all", Always, "HIGH_VALUE_REVIEW")]), NoMetadata);

        var decision = await strategy.EvaluateAsync(
            DomainTestData.CreateReservation(currency: "USD"), DomainTestData.CreateContext(), CancellationToken.None);

        decision.Status.Should().Be(DecisionStatus.APPROVED);
        decision.DepositRate.Should().Be(1m);
        decision.ReasonCode.Should().Be(PolicyReasonCodes.PolicyNotApplicable);
        decision.Reasons.Should().ContainSingle().Which.Should().Contain("USD");
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("Corporate", 0.2)]
    [InlineData("Direct", 0.5)]
    [InlineData(null, 0.5)]
    public async Task EvaluateAsync_DeclaredMetadata_UsedInConditions(string? segment, double expected)
    {
        var metadataKeys = new Dictionary<string, FieldType> { ["market_segment"] = FieldType.Text };
        var corporate = new CompareCondition("metadata.market_segment", CompareOperator.Eq, [FieldValue.Of("Corporate")], null);
        var strategy = new PolicyDecisionStrategy(Document(baseRules: [Base("corporate", 0.2m, corporate), Base("fallback", 0.5m)]), metadataKeys);
        var metadata = segment is null ? null : new Dictionary<string, string> { ["market_segment"] = segment };

        var decision = await strategy.EvaluateAsync(
            DomainTestData.CreateReservation(metadata: metadata), DomainTestData.CreateContext(), CancellationToken.None);

        decision.DepositRate.Should().Be((decimal)expected);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task EvaluateAsync_CancelledToken_Throws()
    {
        var strategy = new PolicyDecisionStrategy(Document(), NoMetadata);

        var act = () => strategy.EvaluateAsync(DomainTestData.CreateReservation(), DomainTestData.CreateContext(), new CancellationToken(true));

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task EvaluateAsync_MetadataDictionaryChangedAfterConstruction_DoesNotAffectStrategy()
    {
        var metadataKeys = new Dictionary<string, FieldType> { ["market_segment"] = FieldType.Text };
        var corporate = new CompareCondition("metadata.market_segment", CompareOperator.Eq, [FieldValue.Of("Corporate")], null);
        var strategy = new PolicyDecisionStrategy(Document(baseRules: [Base("corporate", 0.2m, corporate), Base("fallback", 0.5m)]), metadataKeys);
        metadataKeys.Clear();

        var decision = await strategy.EvaluateAsync(
            DomainTestData.CreateReservation(metadata: new Dictionary<string, string> { ["market_segment"] = "Corporate" }),
            DomainTestData.CreateContext(), CancellationToken.None);

        decision.DepositRate.Should().Be(0.2m);
    }
}
