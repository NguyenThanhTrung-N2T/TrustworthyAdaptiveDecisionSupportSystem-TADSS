using System.Text.Json;
using FluentAssertions;
using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.DTOs.Decisions;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Abstractions.Resilience;
using TADSS.Application.Decisions;
using TADSS.Application.Options;
using TADSS.Application.Strategies;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace TADSS.UnitTests.Application.Decisions;

/// <summary>
/// CT-05: <see cref="DecisionResponseComposer"/> đưa <c>riskAssessment</c> của strategy ra response và vào <c>response_payload</c> khi quyết định
/// là <c>APPROVED</c>; quyết định không có số liệu (mọi strategy hiện tại) cho <c>riskAssessment: null</c>; response luôn hợp lệ theo schema v3.
/// </summary>
public class DecisionResponseComposerRiskAssessmentTests
{
    private const string ResultSchema = "decision-result.schema.json";

    private static readonly DateTimeOffset Now = new(2026, 11, 18, 2, 15, 0, TimeSpan.Zero);

    private static readonly RiskAssessment Assessment = new(0.3m, 0.42m, 2, 14, new DateTimeOffset(2026, 10, 20, 11, 0, 0, TimeSpan.Zero), 6);

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void Compose_ApprovedWithAssessment_ReturnsAndPersistsAssessment()
    {
        var decision = StrategyDecision.Approve(0.6m, "RISK_DEPOSIT", ["Khách có lịch sử không đến."]).WithRiskAssessment(Assessment);

        var composed = CreateComposer().Compose(CreateComposition(decision));

        var dto = ContractSamples.Required(composed.Response.RiskAssessment);
        dto.Should().BeEquivalentTo(new RiskAssessmentDto
        {
            BaseDepositRate = 0.3m,
            RiskScore = 0.42m,
            AdverseCount = 2,
            SettledCount = 14,
            LastAdverseAt = new DateTimeOffset(2026, 10, 20, 11, 0, 0, TimeSpan.Zero),
            CompletionsToBaseRate = 6
        });
        using var payload = JsonDocument.Parse(composed.Record.ResponsePayload);
        var persisted = payload.RootElement.GetProperty("riskAssessment");
        persisted.GetProperty("riskScore").GetDecimal().Should().Be(0.42m);
        persisted.GetProperty("completionsToBaseRate").GetInt32().Should().Be(6);
        AssertSchemaValid(composed.Response);
    }

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData(DecisionStatus.APPROVED)]
    [InlineData(DecisionStatus.NEED_APPROVAL)]
    [InlineData(DecisionStatus.REJECTED)]
    public void Compose_DecisionWithoutAssessment_HasNullAssessment(DecisionStatus status)
    {
        var decision = status switch
        {
            DecisionStatus.APPROVED => StrategyDecision.Approve(0.5m, "TIER_DEPOSIT", ["lý do"]),
            DecisionStatus.NEED_APPROVAL => StrategyDecision.RequireApproval("HIGH_VALUE_REVIEW", ["lý do"]),
            _ => StrategyDecision.Reject("TOO_MANY_EXPIRED", ["lý do"])
        };

        var composed = CreateComposer().Compose(CreateComposition(decision));

        composed.Response.RiskAssessment.Should().BeNull();
        using var payload = JsonDocument.Parse(composed.Record.ResponsePayload);
        payload.RootElement.GetProperty("riskAssessment").ValueKind.Should().Be(JsonValueKind.Null);
        AssertSchemaValid(composed.Response);
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void Compose_CacheHitWithAssessment_KeepsAssessment()
    {
        var decision = StrategyDecision.Approve(0.6m, "RISK_DEPOSIT", ["lý do"]).WithRiskAssessment(Assessment);

        var composed = CreateComposer().Compose(CreateComposition(decision) with { CacheHit = true });

        composed.Response.ExecutionType.Should().Be(ExecutionType.CACHE_HIT);
        ContractSamples.Required(composed.Response.RiskAssessment).AdverseCount.Should().Be(2);
    }

    private static void AssertSchemaValid(DecisionResultDto response)
    {
        var results = ContractSchemas.Evaluate(ResultSchema, JsonSerializer.Serialize(response, TadssJson.Options));
        results.IsValid.Should().BeTrue(ContractSchemas.Describe(results));
    }

    private static DecisionResponseComposer CreateComposer() =>
        new(
            new DepositCalculator(),
            new ApprovalWindowPolicy(MsOptions.Create(new ApprovalOptions { WindowMinutes = 30, MinLeadMinutes = 120 })));

    private static DecisionComposition CreateComposition(StrategyDecision decision)
    {
        var request = ContractSamples.DeserializeRequest(ContractSamples.RequestJson);
        var reservation = DomainTestData.CreateReservation(
            items: [DomainTestData.CreateItem(Now.AddDays(3))],
            totalPrice: 228_000m,
            reservationId: request.ReservationId,
            branchId: request.BranchId);
        var strategy = new RegisteredStrategy(
            new DelegateStrategy((_, _, _) => Task.FromResult(decision)),
            "0123456789abcdef");

        return new DecisionComposition(
            DecisionId: Guid.NewGuid(),
            Request: request,
            Reservation: reservation,
            Strategy: strategy,
            Outcome: new StrategyExecutionOutcome(decision, ExecutionType.AUTOMATED, false, null, 10),
            CacheHit: false,
            NowUtc: Now,
            RequestHash: new string('a', 64),
            IdempotencyKey: "idem-key-risk",
            CorrelationId: "corr-risk");
    }
}
