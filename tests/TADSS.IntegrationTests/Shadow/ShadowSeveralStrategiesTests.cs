using System.Net;
using FluentAssertions;
using TADSS.Application.Abstractions.Persistence;
using TADSS.IntegrationTests.Infrastructure;
using TADSS.Infrastructure.Persistence.Entities;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.IntegrationTests.Shadow;

/// <summary>
/// IT-12 (P6-95): nhiều strategy shadow trên host thật. Strategy chính là Default (không có luật); shadow gồm RiskAdjusted (mục <c>Strategy</c>) và
/// MockAlternative (mục <c>AdditionalStrategies</c>): một request cho một bản <c>PRIMARY</c> và hai bản <c>SHADOW</c> khác strategy, khác <c>decision_id</c>,
/// cùng <c>reservation_id</c>, <c>request_hash</c>, <c>correlation_id</c>.
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class ShadowSeveralStrategiesTests : DecisionApiTestBase
{
    private const string Default = "DefaultDecisionStrategy";
    private const string RiskAdjusted = "RiskAdjustedDecisionStrategy";
    private const string Mock = "MockAlternativeDecisionStrategy";

    private static readonly TimeSpan SettleTimeout = TimeSpan.FromSeconds(10);

    public ShadowSeveralStrategiesTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    /// <inheritdoc />
    protected override bool UseFakeClock => false;

    /// <inheritdoc />
    protected override IEnumerable<KeyValuePair<string, string?>> ConfigurationOverrides =>
    [
        new("Tadss:Shadow:Enabled", "true"),
        new("Tadss:Shadow:Strategy", RiskAdjusted),
        new("Tadss:Shadow:AdditionalStrategies:0", Default),
        new("Tadss:Shadow:AdditionalStrategies:1", Mock),
        new("Tadss:Shadow:SampleRate", "1"),
    ];

    /// <summary>Chính là Default nên shadow Default bị bỏ; còn lại đúng hai bản SHADOW (RiskAdjusted, MockAlternative), mỗi bản một quyết định riêng.</summary>
    [Fact]
    [Trait("CatalogId", "IT-12")]
    public async Task PostDecision_TwoShadowStrategies_StoresOneShadowRecordPerStrategy()
    {
        var body = DecisionRequests.StartingAt(DateTimeOffset.UtcNow.AddDays(7));

        var primary = await PostDecisionAsync(body, NewKey(), "corr-shadow-many");

        primary.Status.Should().Be(HttpStatusCode.OK);
        var shadows = await WaitForShadowAsync(count: 2);
        var primaryRow = (await ReadExecutionsAsync()).Single(row => row.DecisionId == primary.Result.DecisionId);
        primaryRow.StrategyName.Should().Be(Default);
        shadows.Select(row => row.StrategyName).Should().BeEquivalentTo([RiskAdjusted, Mock]);
        shadows.Select(row => row.DecisionId).Should().OnlyHaveUniqueItems().And.NotContain(primaryRow.DecisionId);
        shadows.Should().OnlyContain(row => row.Role == ExecutionRole.SHADOW
                                            && row.IdempotencyKey == null
                                            && row.ReservationId == primaryRow.ReservationId
                                            && row.RequestHash == primaryRow.RequestHash
                                            && row.CorrelationId == "corr-shadow-many");
    }

    private async Task<List<DecisionExecutionEntity>> WaitForShadowAsync(int count)
    {
        var deadline = DateTime.UtcNow + SettleTimeout;
        while (true)
        {
            var shadows = (await ReadExecutionsAsync()).Where(row => row.Role == ExecutionRole.SHADOW).ToList();
            if (shadows.Count >= count)
            {
                return shadows;
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Chưa có đủ {count} bản SHADOW sau {SettleTimeout.TotalSeconds} giây (hiện có {shadows.Count}).");
            }

            await Task.Delay(50);
        }
    }
}
