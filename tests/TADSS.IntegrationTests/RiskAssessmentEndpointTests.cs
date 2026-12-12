using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.DTOs.Decisions;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Options;
using TADSS.Application.Strategies;
using TADSS.IntegrationTests.Infrastructure;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.IntegrationTests;

/// <summary>
/// CT-05: <c>riskAssessment</c> của contract v3 đi trọn đường trên PostgreSQL + Redis thật — strategy gắn số liệu vào quyết định <c>APPROVED</c>
/// (<see cref="StrategyDecision.WithRiskAssessment"/>), runtime trả ở response, lưu trong <c>response_payload</c> (không cần migration), trả lại khi
/// replay cùng khóa, ở chi tiết quyết định và khi lấy từ cache Redis; quyết định không có số liệu cho <c>riskAssessment: null</c>.
/// Router thật chọn strategy giả qua <c>Tadss:Routing:DefaultStrategy</c>.
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class RiskAssessmentEndpointTests : DecisionApiTestBase
{
    private static readonly RiskAssessment Assessment =
        new(0.3m, 0.42m, 2, 14, new DateTimeOffset(2026, 10, 20, 18, 0, 0, TimeSpan.FromHours(7)), 6);

    private readonly ScriptedStrategy _strategy = new()
    {
        Behavior = (_, _) => Task.FromResult(
            StrategyDecision.Approve(0.6m, "RISK_DEPOSIT", ["Khách có lịch sử không đến."]).WithRiskAssessment(Assessment))
    };

    public RiskAssessmentEndpointTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    /// <inheritdoc />
    protected override IEnumerable<KeyValuePair<string, string?>> ConfigurationOverrides =>
        [new(StrategyRoutingOptions.SectionName + ":DefaultStrategy", _strategy.StrategyName)];

    /// <inheritdoc />
    protected override void ConfigureHostServices(IServiceCollection services)
    {
        services.RemoveAll<IStrategyRegistry>();
        services.AddSingleton<IStrategyRegistry>(sp =>
            new ExtendedStrategyRegistry(new ProbeStrategyRegistry(ActivatorUtilities.CreateInstance<StrategyRegistry>(sp)), _strategy));
    }

    /// <summary>Response, <c>response_payload</c>, replay cùng khóa và chi tiết đều mang đúng <c>riskAssessment</c> của strategy.</summary>
    [Fact]
    [Trait("CatalogId", "CT-05")]
    public async Task PostDecision_StrategyWithAssessment_ReturnsPersistsAndReplaysAssessment()
    {
        var key = NewKey();

        var response = await PostDecisionAsync(HistoryEventSamples.RequestWith(HistoryEventSamples.Valid), key);
        var replay = await PostDecisionAsync(HistoryEventSamples.RequestWith(HistoryEventSamples.Valid), key);

        response.Status.Should().Be(HttpStatusCode.OK);
        response.Result.Status.Should().Be(DecisionStatus.APPROVED);
        ContractSamples.Required(response.Result.Deposit).Rate.Should().Be(0.6m);
        AssertAssessment(response.Result.RiskAssessment);
        replay.Bytes.Should().Equal(response.Bytes);
        _strategy.InvocationCount.Should().Be(1);

        var row = (await ReadExecutionsAsync()).Should().ContainSingle().Subject;
        using var payload = JsonDocument.Parse(row.ResponsePayload);
        payload.RootElement.GetProperty("riskAssessment").GetProperty("settledCount").GetInt32().Should().Be(14);

        var detail = await GetDecisionAsync(response.Result.DecisionId);
        detail.Status.Should().Be(HttpStatusCode.OK);
        AssertAssessment(detail.Detail.Result.RiskAssessment);
    }

    /// <summary>Quyết định lấy từ cache Redis (khóa idempotency khác, cùng nội dung) giữ nguyên <c>riskAssessment</c>.</summary>
    [Fact]
    [Trait("CatalogId", "CT-05")]
    public async Task PostDecision_CacheHit_KeepsAssessment()
    {
        _strategy.Policy = StrategyCachePolicy.Enabled(TimeSpan.FromMinutes(5));

        var first = await PostDecisionAsync(DecisionRequests.Valid(), NewKey());
        var cached = await PostDecisionAsync(DecisionRequests.Valid(), NewKey());

        first.Status.Should().Be(HttpStatusCode.OK);
        cached.Status.Should().Be(HttpStatusCode.OK);
        cached.Result.ExecutionType.Should().Be(ExecutionType.CACHE_HIT);
        AssertAssessment(cached.Result.RiskAssessment);
        _strategy.InvocationCount.Should().Be(1);
    }

    /// <summary>Strategy trả quyết định không có số liệu (như mọi strategy hiện tại) ⇒ <c>riskAssessment: null</c> ở response và chi tiết.</summary>
    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData(DecisionStatus.APPROVED)]
    [InlineData(DecisionStatus.REJECTED)]
    public async Task PostDecision_StrategyWithoutAssessment_ReturnsNull(DecisionStatus status)
    {
        _strategy.Behavior = (_, _) => Task.FromResult(status == DecisionStatus.APPROVED
            ? ScriptedStrategy.Approve()
            : StrategyDecision.Reject("TOO_MANY_EXPIRED", ["lý do"]));

        var response = await PostDecisionAsync(DecisionRequests.Valid(), NewKey());

        response.Status.Should().Be(HttpStatusCode.OK);
        response.Result.Status.Should().Be(status);
        response.Result.RiskAssessment.Should().BeNull();
        response.Body.Should().Contain("\"riskAssessment\":null");
        (await GetDecisionAsync(response.Result.DecisionId)).Detail.Result.RiskAssessment.Should().BeNull();
    }

    private static void AssertAssessment(RiskAssessmentDto? actual)
    {
        var dto = ContractSamples.Required(actual);
        dto.BaseDepositRate.Should().Be(0.3m);
        dto.RiskScore.Should().Be(0.42m);
        dto.AdverseCount.Should().Be(2);
        dto.SettledCount.Should().Be(14);
        dto.LastAdverseAt.Should().Be(new DateTimeOffset(2026, 10, 20, 11, 0, 0, TimeSpan.Zero));
        dto.CompletionsToBaseRate.Should().Be(6);
    }
}
