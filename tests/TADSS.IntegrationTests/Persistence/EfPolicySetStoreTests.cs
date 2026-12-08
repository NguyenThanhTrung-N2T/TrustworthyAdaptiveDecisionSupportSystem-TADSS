using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Abstractions.Persistence;
using TADSS.Infrastructure.Persistence;
using TADSS.IntegrationTests.Infrastructure;
using TADSS.IntegrationTests.Migrations;
using Xunit;

namespace TADSS.IntegrationTests.Persistence;

/// <summary>
/// IT-16 (Epic 6D, K7): <see cref="EfPolicySetStore"/> trên PostgreSQL thật — ghi mới trả id, ghi lại cùng băm trả cùng id (kể cả 20 scope
/// song song: đúng một dòng, đi qua nhánh <c>23505</c>), nội dung đọc lại băm ra đúng giá trị cũ; <see cref="EfDecisionAuditStore"/> ghi và
/// đọc lại ba cột nguồn gốc, bản ghi trước 6D (cột null) vẫn đọc được.
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class EfPolicySetStoreTests : IntegrationTestBase
{
    private static readonly DateTimeOffset LoadedAt = new DateTimeOffset(2026, 12, 7, 8, 0, 0, TimeSpan.Zero).AddTicks(1234560);

    public EfPolicySetStoreTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    private static EfPolicySetStore StoreOver(TadssDbContext db) => new(db, NullLogger<EfPolicySetStore>.Instance);

    private static EfDecisionAuditStore AuditOver(TadssDbContext db) => new(db, NullLogger<EfDecisionAuditStore>.Instance);

    /// <summary>Bộ chính sách giả: nguyên văn manifest có khoảng trắng và xuống dòng LF để kiểm jsonb không làm đổi chuỗi.</summary>
    private static PolicySetRecord NewPolicySet(string setVersion = "2026-12-07.1")
    {
        var manifest = "{\n  \"setVersion\": \"" + setVersion + "\",\n  \"note\": \"Bộ chính sách thử\"\n}\n";
        var content = new JsonObject
        {
            ["manifest"] = manifest,
            ["files"] = new JsonObject { ["routing.json"] = "{ \"default\" : \"smashcourt-default\" }\n" },
        };
        return new PolicySetRecord(setVersion, Sha256Hex(manifest), content.ToJsonString(), LoadedAt);
    }

    private static string Sha256Hex(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    private Task<int> CountPolicySetsAsync() =>
        AuditSchemaSql.ScalarAsync<int>(ConnectionString, $"SELECT count(*) FROM {AuditSchemaSql.PolicySets}");

    private static DecisionExecutionRecord NewExecution(Guid? policySetId = null, string? experimentId = null, string? arm = null) =>
        new(
            DecisionId: Guid.NewGuid(),
            ReservationId: Guid.NewGuid(),
            BranchId: Guid.NewGuid(),
            Role: ExecutionRole.PRIMARY,
            StrategyName: "smashcourt-default",
            StrategyVersion: "2.2.0",
            StrategyStatus: DecisionStatus.APPROVED,
            Status: DecisionStatus.APPROVED,
            DepositRate: 0.3m,
            DepositAmount: 90000m,
            ReasonCode: "RULE_APPROVED",
            ExecutionType: ExecutionType.AUTOMATED,
            ExecutionTimeMs: 3,
            FallbackUsed: false,
            FailureReason: null,
            CacheHit: false,
            ApprovalExpiresAt: null,
            RequestHash: new string('d', 64),
            RequestPayload: "{}",
            ResponsePayload: "{}",
            IdempotencyKey: null,
            CorrelationId: null,
            CreatedAt: LoadedAt,
            PolicySetId: policySetId,
            ExperimentId: experimentId,
            Arm: arm);

    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task EnsurePersisted_NewContent_StoresOneRowAndContentRehashesToSameValue()
    {
        var record = NewPolicySet();

        await using var db = CreateDbContext();
        var id = await StoreOver(db).EnsurePersistedAsync(record, CancellationToken.None);

        id.Should().NotBeEmpty();
        (await CountPolicySetsAsync()).Should().Be(1);
        (await AuditSchemaSql.ScalarAsync<string>(ConnectionString,
            $"SELECT id::text || '|' || set_version || '|' || content_sha256 FROM {AuditSchemaSql.PolicySets}"))
            .Should().Be($"{id}|{record.SetVersion}|{record.ContentSha256}");
        (await AuditSchemaSql.ScalarAsync<DateTime>(ConnectionString, $"SELECT created_at FROM {AuditSchemaSql.PolicySets}"))
            .Should().Be(LoadedAt.UtcDateTime);

        // jsonb chuẩn hóa khoảng trắng của khung JSON nhưng giữ nguyên giá trị chuỗi: băm lại nguyên văn manifest ra đúng băm cũ
        var storedManifest = await AuditSchemaSql.ScalarAsync<string>(ConnectionString, $"SELECT content ->> 'manifest' FROM {AuditSchemaSql.PolicySets}");
        Sha256Hex(storedManifest).Should().Be(record.ContentSha256);
    }

    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task EnsurePersisted_SameContentTwice_ReturnsSameIdWithoutNewRow()
    {
        var record = NewPolicySet();
        Guid first;
        await using (var db = CreateDbContext())
        {
            first = await StoreOver(db).EnsurePersistedAsync(record, CancellationToken.None);
        }

        // Lần nạp sau (khởi động lại) mang thời điểm khác nhưng cùng nội dung: vẫn là dòng cũ
        await using var second = CreateDbContext();
        var again = await StoreOver(second).EnsurePersistedAsync(record with { CreatedAt = LoadedAt.AddHours(1) }, CancellationToken.None);

        again.Should().Be(first);
        (await CountPolicySetsAsync()).Should().Be(1);
    }

    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task EnsurePersisted_DifferentContent_StoresSeparateRows()
    {
        await using var db = CreateDbContext();
        var store = StoreOver(db);

        var first = await store.EnsurePersistedAsync(NewPolicySet("2026-12-07.1"), CancellationToken.None);
        var second = await store.EnsurePersistedAsync(NewPolicySet("2026-12-07.2"), CancellationToken.None);

        second.Should().NotBe(first);
        (await CountPolicySetsAsync()).Should().Be(2);
    }

    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task EnsurePersisted_ConcurrentTwenty_ExactlyOneRowAndSameId()
    {
        const int concurrency = 20;
        var record = NewPolicySet();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(0, concurrency).Select(_ => Task.Run(async () =>
        {
            // Mỗi task một DbContext và store riêng, như nhiều instance cùng khởi động
            await using var db = CreateDbContext();
            var store = StoreOver(db);
            await start.Task;
            return await store.EnsurePersistedAsync(record, CancellationToken.None);
        })).ToArray();
        start.SetResult();
        var ids = await Task.WhenAll(tasks);

        (await CountPolicySetsAsync()).Should().Be(1);
        ids.Distinct().Should().ContainSingle("mọi lời gọi cùng trỏ về một dòng");
    }

    /// <summary>
    /// Lỗi ghi không phải trùng nội dung (ở đây: <c>set_version</c> dài hơn cột 64 ký tự, PostgreSQL 22001) không được coi là "instance khác đã lưu":
    /// lỗi được ném ra để bộ nạp báo <c>PersistenceFailed</c> và giữ bộ cũ, không có dòng nào được ghi.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task EnsurePersisted_NonUniqueDatabaseError_PropagatesWithoutRow()
    {
        var record = NewPolicySet() with { SetVersion = new string('v', 65) };

        await using var db = CreateDbContext();
        var act = () => StoreOver(db).EnsurePersistedAsync(record, CancellationToken.None);

        (await act.Should().ThrowAsync<DbUpdateException>())
            .Which.InnerException.Should().BeOfType<PostgresException>().Which.SqlState.Should().Be("22001");
        (await CountPolicySetsAsync()).Should().Be(0);
    }

    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task InsertExecution_WithProvenance_ReadsBackAllThreeColumns()
    {
        await using var db = CreateDbContext();
        var policySetId = await StoreOver(db).EnsurePersistedAsync(NewPolicySet(), CancellationToken.None);
        var record = NewExecution(policySetId, experimentId: "exp-1", arm: "treatment");

        await AuditOver(db).InsertExecutionAsync(record, CancellationToken.None);

        await using var reader = CreateDbContext();
        var detail = await AuditOver(reader).GetDecisionDetailAsync(record.DecisionId, CancellationToken.None);
        detail.Should().NotBeNull();
        detail?.Execution.PolicySetId.Should().Be(policySetId);
        detail?.Execution.ExperimentId.Should().Be("exp-1");
        detail?.Execution.Arm.Should().Be("treatment");
        detail?.Execution.RiskTableId.Should().BeNull("đợt A không dùng bảng rủi ro");
        detail?.Execution.RiskFallbackReason.Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task GetDetail_RowWrittenBeforePolicySets_ReadsWithNullProvenance()
    {
        // Dòng ghi bằng SQL chỉ có các cột trước 6D, như dữ liệu đã có trên Neon trước migration
        var decisionId = await AuditSchemaSql.InsertValidExecutionAsync(ConnectionString);

        await using var db = CreateDbContext();
        var detail = await AuditOver(db).GetDecisionDetailAsync(decisionId, CancellationToken.None);

        detail.Should().NotBeNull();
        detail?.Execution.Should().BeEquivalentTo(new
        {
            PolicySetId = (Guid?)null,
            ExperimentId = (string?)null,
            Arm = (string?)null,
            RiskTableId = (Guid?)null,
            RiskFallbackReason = (string?)null,
        });
    }
}
