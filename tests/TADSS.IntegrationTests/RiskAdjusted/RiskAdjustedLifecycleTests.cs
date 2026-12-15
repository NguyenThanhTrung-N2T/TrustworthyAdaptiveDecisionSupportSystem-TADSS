using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Abstractions.Persistence;
using TADSS.IntegrationTests.Infrastructure;
using TADSS.Runtime.Api.Composition;
using TADSS.Strategies.RiskAdjusted;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.IntegrationTests.RiskAdjusted;

/// <summary>
/// IT-17 hành trình (4) và (6), giai đoạn PRIMARY: vòng đời của quyết định do <c>RiskAdjusted</c> trả (outcome, chi tiết, hàng chờ duyệt, override) và đổi bảng
/// đang dùng bằng biến môi trường <c>Tadss__Strategies__RiskAdjusted__ActiveTable</c> như compose deploy; audit ghi tên, phiên bản strategy, mã lý do và <c>reasons</c>.
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class RiskAdjustedLifecycleTests : RiskAdjustedTestBase
{
    private const string NoShowBody = """{"outcome":"NO_SHOW","occurredAt":"2026-11-20T20:30:00+07:00"}""";
    private const string CompletedBody = """{"outcome":"COMPLETED","occurredAt":"2026-11-20T20:30:00+07:00"}""";
    private const string ApproveBody = """{"action":"APPROVE","deposit":{"rate":0.8},"reason":"Khách hai lần không đến, quản lý giữ cọc cao"}""";
    private const string ManagerId = "manager-risk-01";

    /// <summary>Ca vector của bảng <c>hotel-v1</c> (khách GOLD hủy 1 lần, đặt trước 31 ngày, EUR).</summary>
    private const string HotelVectorId = "lead-44640";

    public RiskAdjustedLifecycleTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    /// <summary>
    /// (4) P1 bị nâng ⇒ báo <c>NO_SHOW</c>, P3 bị nâng ⇒ báo <c>COMPLETED</c>: chi tiết của từng quyết định giữ mức cọc, <c>riskAssessment</c>, strategy và outcome đã báo.
    /// P8 (2 lần không đến) ⇒ <c>RiskAdjusted</c> giữ <c>NEED_APPROVAL</c> của nền ⇒ vào hàng chờ duyệt của chi nhánh ⇒ quản lý duyệt ⇒ rời hàng chờ, chi tiết có override.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "IT-17")]
    public async Task Lifecycle_RaisedAndPendingDecisions_SupportOutcomeDetailAndOverride()
    {
        UsePrimaryPhase();
        foreach (var (code, outcomeBody, outcome) in new[] { ("P1", NoShowBody, DecisionOutcome.NO_SHOW), ("P3", CompletedBody, DecisionOutcome.COMPLETED) })
        {
            var persona = RiskAdjustedRequests.Of(code);
            var (posted, _) = await PostPersonaAsync(persona);
            AssertRiskAdjusted(posted.Result, persona.Vector);

            var reported = await PostOutcomeAsync(posted.Result.DecisionId, outcomeBody, NewKey());
            reported.Status.Should().Be(HttpStatusCode.OK, reported.Body);

            var detail = (await GetDecisionAsync(posted.Result.DecisionId)).Detail;
            detail.Execution.StrategyName.Should().Be(RiskAdjusted);
            detail.Result.ReasonCode.Should().Be(RiskAdjustedDecisionStrategy.RiskAdjustedDepositReasonCode);
            ContractSamples.Required(detail.Result.Deposit).Rate.Should().Be(persona.Vector.Expected.Rate);
            detail.Result.RiskAssessment.Should().BeEquivalentTo(posted.Result.RiskAssessment);
            ContractSamples.Required(detail.Outcome).Outcome.Should().Be(outcome);
        }

        var reviewed = RiskAdjustedRequests.Of("P8");
        var (pending, _) = await PostPersonaAsync(reviewed);
        AssertRiskAdjusted(pending.Result, reviewed.Vector);
        var branch = $"?branchId={ContractSamples.DeserializeRequest(DecisionRequests.Valid()).BranchId}";
        (await GetPendingApprovalsAsync(branch)).Pending.Items.Should().ContainSingle(item => item.DecisionId == pending.Result.DecisionId);

        var approved = await PostOverrideAsync(pending.Result.DecisionId, ApproveBody, NewKey(), ManagerId);

        approved.Status.Should().Be(HttpStatusCode.OK, approved.Body);
        (await GetPendingApprovalsAsync(branch)).Pending.Items.Should().NotContain(item => item.DecisionId == pending.Result.DecisionId);
        var overridden = ContractSamples.Required((await GetDecisionAsync(pending.Result.DecisionId)).Detail.Override);
        overridden.Action.Should().Be(OverrideAction.APPROVE);
        ContractSamples.Required(overridden.Deposit).Rate.Should().Be(0.8m);
    }

    /// <summary>
    /// (6) <c>Tadss__Strategies__RiskAdjusted__ActiveTable = hotel-v1</c> và <c>Tadss__Routing__AdverseHistoryCounters__0 = Cancelled</c> (bảng khách sạn tính hủy là
    /// thiệt hại) ⇒ đơn EUR của ca vector <c>lead-44640</c> đi <c>RiskAdjusted</c> với đúng mức của file vector; <c>reasons</c> ghi id + SHA-256 của bảng mới, không
    /// còn <c>smashcourt-v1</c>; hàng audit ghi tên, phiên bản strategy, mã lý do và cùng <c>reasons</c> với response.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "IT-17")]
    public async Task PostDecision_ActiveTableFromEnvironment_ReasonsAndAuditNameNewTable()
    {
        UsePrimaryPhase();
        SetEnvironment(
            ("Tadss__Strategies__RiskAdjusted__ActiveTable", "hotel-v1"),
            ("Tadss__Routing__AdverseHistoryCounters__0", "Cancelled"));
        var vector = RiskAdjustedVectors.Get(HotelVectorId);
        var body = RiskAdjustedRequests.Build(RiskAdjustedRequests.CustomerOf(vector), vector, Guid.NewGuid(), Guid.NewGuid());

        var response = await PostDecisionAsync(body, NewKey());

        response.Status.Should().Be(HttpStatusCode.OK, response.Body);
        AssertRiskAdjusted(response.Result, vector);
        var table = ActiveTable();
        table.Id.Should().Be("hotel-v1");
        response.Result.Reasons.Should().Contain(line => line.Contains($"bảng hotel-v1 (SHA-256 {table.ContentSha256})", StringComparison.Ordinal))
            .And.NotContain(line => line.Contains("smashcourt-v1", StringComparison.Ordinal));

        var row = (await ReadExecutionsAsync()).Should().ContainSingle(execution => execution.Role == ExecutionRole.PRIMARY).Subject;
        row.StrategyName.Should().Be(RiskAdjusted);
        row.StrategyVersion.Should().Be(Strategies.ResolveByName(RiskAdjusted).Strategy.StrategyVersion).And.NotBeNullOrEmpty();
        row.ReasonCode.Should().Be(RiskAdjustedDecisionStrategy.RiskAdjustedDepositReasonCode);
        using var payload = JsonDocument.Parse(row.ResponsePayload);
        payload.RootElement.GetProperty("reasons").EnumerateArray().Select(item => item.GetString())
            .Should().Equal(response.Result.Reasons);
    }

    /// <summary>Bảng mà host đang dùng, dựng độc lập từ cấu hình cuối cùng của host (cùng đường với composition root), không đọc qua strategy đã đăng ký.</summary>
    private RiskTable ActiveTable()
    {
        var configuration = Host.Services.GetRequiredService<IConfiguration>();
        var calendar = Host.Services.GetRequiredService<BranchCalendar>();
        return ((RiskAdjustedDecisionStrategy)StrategyRegistrations.CreateRiskAdjusted(configuration, calendar).Strategy).Table;
    }
}
