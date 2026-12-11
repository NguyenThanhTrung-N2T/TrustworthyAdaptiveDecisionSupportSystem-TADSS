using System.Net;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Shared.DecisionContractSDK.Enums;
using TADSS.IntegrationTests.Infrastructure;
using Xunit;

namespace TADSS.IntegrationTests.Migrations;

/// <summary>
/// IT-15 (mở rộng, cơ sở của deploy R1 hai bước): mã hiện tại (đã gỡ bộ máy chính sách) chạy được trên database còn dừng ở migration
/// <c>PolicySetsAndDecisionProvenance</c> (schema đợt A: còn bảng <c>policy_sets</c> và năm cột nguồn gốc nullable). Host khởi động với
/// <c>ApplyMigrationsOnStartup=false</c> khi còn migration chờ, ghi và đọc quyết định được, quyết định có sẵn mang nguồn gốc vẫn đọc được,
/// hàng chờ duyệt / override / outcome chạy bình thường, và app không tự migrate.
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class R1CodeOnStageASchemaTests : DecisionApiTestBase
{
    private const string StageAMigration = "PolicySetsAndDecisionProvenance";
    private const string BranchQuery = "?branchId=1f2e3d4c-0000-4000-8000-000000000001";
    private const string ApproveBody = """{"action":"APPROVE","deposit":{"rate":0.3},"reason":"Khách quen, chi nhánh bảo lãnh"}""";
    private const string OutcomeBody = """{"outcome":"NO_SHOW","occurredAt":"2026-11-20T18:30:00+07:00"}""";
    private const string ActorId = "manager-01";

    private string _stageAConnection = string.Empty;
    private List<string> _allMigrations = [];

    public R1CodeOnStageASchemaTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    // Host trỏ tới database stage A thay vì database đã migrate đầy đủ của lớp cơ sở; không bật tự áp migration
    protected override IEnumerable<KeyValuePair<string, string?>> ConfigurationOverrides =>
    [
        new("ConnectionStrings:DefaultConnection", _stageAConnection),
        new("Tadss:Database:ApplyMigrationsOnStartup", "false"),
    ];

    protected override void ConfigureHostServices(IServiceCollection services) =>
        TadssWebApplicationFactory.ReplaceDbContext(services, _stageAConnection);

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var database = await CreateAdditionalDatabaseAsync(fromTemplate: false);
        _stageAConnection = Infrastructure.BuildConnectionString(database);
        await using var db = CreateDbContext(_stageAConnection);
        _allMigrations = db.Database.GetMigrations().ToList();
        var stageA = _allMigrations.First(id => id.EndsWith("_" + StageAMigration, StringComparison.Ordinal));
        await db.GetService<IMigrator>().MigrateAsync(stageA);
    }

    /// <summary>
    /// Khởi động và <c>/health/ready</c> thành công khi còn migration chờ; POST ghi hàng mới (cột nguồn gốc null); GET đọc được cả hàng mới lẫn hàng
    /// "có sẵn" mang đủ năm cột nguồn gốc (gắn bộ chính sách); database vẫn dừng ở migration đợt A.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "IT-15")]
    public async Task Startup_PendingMigration_WritesAndReadsDecisionsAndDoesNotMigrate()
    {
        (await Api.GetAsync("/health/ready")).StatusCode.Should().Be(HttpStatusCode.OK, "còn migration chờ không được chặn khởi động");

        var source = await PostDecisionAsync(DecisionRequests.Valid(), NewKey());
        source.Status.Should().Be(HttpStatusCode.OK);
        var stageARowId = await InsertStageARowAsync(source.Result.DecisionId);
        var created = await PostDecisionAsync(
            DecisionRequests.StartingAt(new DateTimeOffset(2026, 11, 21, 18, 0, 0, TimeSpan.FromHours(7))), NewKey());

        created.Status.Should().Be(HttpStatusCode.OK);
        (await ProvenanceColumnsAreNullAsync(created.Result.DecisionId)).Should().BeTrue("mã R1 không ghi năm cột nguồn gốc");
        var createdDetail = await GetDecisionAsync(created.Result.DecisionId);
        var stageADetail = await GetDecisionAsync(stageARowId);
        createdDetail.Status.Should().Be(HttpStatusCode.OK);
        createdDetail.Detail.Result.Status.Should().Be(created.Result.Status);
        stageADetail.Status.Should().Be(HttpStatusCode.OK);
        stageADetail.Detail.DecisionId.Should().Be(stageARowId);
        (await CountExecutionsAsync()).Should().Be(3);
        await AssertStillAtStageAAsync();
    }

    /// <summary>
    /// Hàng chờ duyệt, override (APPROVE) và outcome chạy trên schema đợt A: quyết định <c>NEED_APPROVAL</c> hiện trong hàng chờ, override rồi
    /// rời hàng chờ, outcome ghi được; database vẫn dừng ở migration đợt A.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "IT-15")]
    public async Task Governance_PendingMigration_PendingApprovalsOverrideAndOutcomeWork()
    {
        var pending = await CreatePendingDecisionAsync();
        var queue = await GetPendingApprovalsAsync(BranchQuery);
        queue.Status.Should().Be(HttpStatusCode.OK);
        queue.Pending.Items.Select(item => item.DecisionId).Should().Contain(pending.DecisionId);

        var overridden = await PostOverrideAsync(pending.DecisionId, ApproveBody, NewKey(), ActorId);
        var outcome = await PostOutcomeAsync(pending.DecisionId, OutcomeBody, NewKey());

        overridden.Status.Should().Be(HttpStatusCode.OK);
        overridden.Override.Action.Should().Be(OverrideAction.APPROVE);
        outcome.Status.Should().Be(HttpStatusCode.OK);
        outcome.Outcome.Outcome.Should().Be(DecisionOutcome.NO_SHOW);
        var detail = (await GetDecisionAsync(pending.DecisionId)).Detail;
        detail.Override.Should().NotBeNull();
        detail.Outcome.Should().NotBeNull();
        (await GetPendingApprovalsAsync(BranchQuery)).Pending.Items
            .Select(item => item.DecisionId).Should().NotContain(pending.DecisionId);
        await AssertStillAtStageAAsync();
    }

    // Dựng một hàng của đợt A: bản sao một quyết định đã ghi (bảng chỉ ghi thêm nên không UPDATE được) gắn bộ chính sách và đủ năm cột nguồn gốc
    private async Task<Guid> InsertStageARowAsync(Guid sourceDecisionId)
    {
        var policySetId = await AuditSchemaSql.InsertValidPolicySetAsync(_stageAConnection);
        var decisionId = Guid.NewGuid();
        await AuditSchemaSql.ExecuteAsync(_stageAConnection, $"""
            CREATE TEMP TABLE stage_a_copy AS SELECT * FROM tadss.decision_executions WHERE decision_id = '{sourceDecisionId}';
            UPDATE stage_a_copy
            SET id = gen_random_uuid(), decision_id = '{decisionId}', idempotency_key = NULL, policy_set_id = '{policySetId}', experiment_id = 'off-peak-2026-12',
                arm = 'control', risk_table_id = gen_random_uuid(), risk_fallback_reason = 'NOT_ACTIVATED';
            INSERT INTO tadss.decision_executions SELECT * FROM stage_a_copy;
            """);
        return decisionId;
    }

    private Task<bool> ProvenanceColumnsAreNullAsync(Guid decisionId) =>
        AuditSchemaSql.ScalarAsync<bool>(_stageAConnection, $"""
            SELECT policy_set_id IS NULL AND experiment_id IS NULL AND arm IS NULL AND risk_table_id IS NULL AND risk_fallback_reason IS NULL
            FROM tadss.decision_executions WHERE decision_id = '{decisionId}'
            """);

    private Task<long> CountExecutionsAsync() =>
        AuditSchemaSql.ScalarAsync<long>(_stageAConnection, "SELECT count(*) FROM tadss.decision_executions");

    private async Task AssertStillAtStageAAsync()
    {
        await using var db = CreateDbContext(_stageAConnection);
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToList();
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();

        applied.Last().Should().EndWith("_" + StageAMigration, "app không được tự áp migration RemovePolicyEngineSchema");
        pending.Should().NotBeEmpty("migration gỡ bộ máy chính sách vẫn đang chờ");
        pending.Should().Equal(_allMigrations.Skip(applied.Count));
    }
}
