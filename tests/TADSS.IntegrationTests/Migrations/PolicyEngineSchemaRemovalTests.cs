using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using TADSS.IntegrationTests.Infrastructure;
using TADSS.Infrastructure.Persistence;
using Xunit;

namespace TADSS.IntegrationTests.Migrations;

/// <summary>
/// IT-15: migration <c>RemovePolicyEngineSchema</c> gỡ sạch phần schema mà <c>PolicySetsAndDecisionProvenance</c> đã thêm. Schema cuối
/// trùng hẳn schema trước khi có bộ máy chính sách; gỡ được cả trên database đã có bộ chính sách và quyết định mang nguồn gốc (như bản
/// deploy), không mất quyết định nào; <c>Down</c> dựng lại đúng bảng, trigger chỉ ghi thêm, ràng buộc và khóa ngoại cũ.
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class PolicyEngineSchemaRemovalTests : IntegrationTestBase
{
    private const string PolicySetsMigration = "PolicySetsAndDecisionProvenance";
    private const string RemovalMigration = "RemovePolicyEngineSchema";

    private static readonly string[] ProvenanceColumns = ["policy_set_id", "experiment_id", "arm", "risk_table_id", "risk_fallback_reason"];

    public PolicyEngineSchemaRemovalTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    [Fact]
    [Trait("CatalogId", "IT-15")]
    public async Task Migrate_Latest_SchemaEqualsSchemaBeforePolicyEngine()
    {
        var beforePolicyEngine = await DatabaseAtAsync(PolicySetsMigration, offset: -1);

        (await AuditSchemaSql.SchemaFingerprintAsync(ConnectionString))
            .Should().Equal(await AuditSchemaSql.SchemaFingerprintAsync(beforePolicyEngine));
        (await TableExistsAsync(ConnectionString, "policy_sets")).Should().BeFalse();
        foreach (var column in ProvenanceColumns)
        {
            (await ColumnExistsAsync(ConnectionString, column)).Should().BeFalse($"cột {column} đã được gỡ");
        }
    }

    [Fact]
    [Trait("CatalogId", "IT-15")]
    public async Task Migrate_RemovalOnDatabaseWithPolicyData_KeepsEveryDecision()
    {
        // Database như bản deploy: có bộ chính sách, quyết định mang đủ năm cột nguồn gốc và quyết định không có nguồn gốc
        var connection = await DatabaseAtAsync(PolicySetsMigration, offset: 0);
        var policySetId = await AuditSchemaSql.InsertValidPolicySetAsync(connection);
        var withProvenance = AuditSchemaSql.ValidExecution();
        withProvenance["policy_set_id"] = policySetId;
        withProvenance["experiment_id"] = "off-peak-2026-12";
        withProvenance["arm"] = "control";
        withProvenance["risk_table_id"] = Guid.NewGuid();
        withProvenance["risk_fallback_reason"] = "NOT_ACTIVATED";
        await AuditSchemaSql.InsertAsync(connection, AuditSchemaSql.Executions, withProvenance);
        var plainDecisionId = await AuditSchemaSql.InsertValidExecutionAsync(connection);

        await using (var db = CreateDbContext(connection))
        {
            await db.GetService<IMigrator>().MigrateAsync(Target(db, RemovalMigration, offset: 0));
        }

        (await AuditSchemaSql.ScalarAsync<long>(connection, "SELECT count(*) FROM tadss.decision_executions")).Should().Be(2);
        (await AuditSchemaSql.ScalarAsync<long>(connection,
                $"SELECT count(*) FROM tadss.decision_executions WHERE decision_id IN ('{withProvenance["decision_id"]}', '{plainDecisionId}')"))
            .Should().Be(2, "gỡ cột không được làm mất quyết định nào");
        (await TableExistsAsync(connection, "policy_sets")).Should().BeFalse();
    }

    [Fact]
    [Trait("CatalogId", "IT-15")]
    public async Task Migrate_RemovalDownThenUp_RestoresPolicySchemaThenRemovesItAgain()
    {
        var withPolicyEngine = await DatabaseAtAsync(PolicySetsMigration, offset: 0);
        var expectedWithPolicyEngine = await AuditSchemaSql.SchemaFingerprintAsync(withPolicyEngine);
        var expectedLatest = await AuditSchemaSql.SchemaFingerprintAsync(ConnectionString);

        await using var db = CreateDbContext();
        var migrator = db.GetService<IMigrator>();

        // Down: đúng bảng, cột, ràng buộc, khóa ngoại và trigger của bản có bộ máy chính sách
        await migrator.MigrateAsync(Target(db, PolicySetsMigration, offset: 0));
        (await AuditSchemaSql.SchemaFingerprintAsync(ConnectionString)).Should().Equal(expectedWithPolicyEngine);
        await AuditSchemaSql.InsertValidPolicySetAsync(ConnectionString);
        var update = () => AuditSchemaSql.ExecuteAsync(ConnectionString, "UPDATE tadss.policy_sets SET set_version = 'sửa'");
        await update.Should().ThrowAsync<PostgresException>("trigger chỉ ghi thêm của policy_sets phải được dựng lại");

        // Up lại: gỡ được cả khi bảng vừa dựng lại đã có dữ liệu
        await migrator.MigrateAsync(Target(db, RemovalMigration, offset: 0));
        (await AuditSchemaSql.SchemaFingerprintAsync(ConnectionString)).Should().Equal(expectedLatest);
    }

    // Database trống áp tới migration cách migration tên name đúng offset bước (âm là trước nó)
    private async Task<string> DatabaseAtAsync(string name, int offset)
    {
        var database = await CreateAdditionalDatabaseAsync(fromTemplate: false);
        var connection = Infrastructure.BuildConnectionString(database);
        await using var db = CreateDbContext(connection);
        await db.GetService<IMigrator>().MigrateAsync(Target(db, name, offset));
        return connection;
    }

    private static string Target(TadssDbContext db, string name, int offset)
    {
        var migrations = db.Database.GetMigrations().ToList();
        var index = migrations.FindIndex(id => id.EndsWith("_" + name, StringComparison.Ordinal));
        index.Should().BeGreaterThan(0, $"phải có migration {name} và có migration trước nó");
        return migrations[index + offset];
    }

    private static Task<bool> TableExistsAsync(string connectionString, string table) =>
        AuditSchemaSql.ScalarAsync<bool>(connectionString,
            $"SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_schema = 'tadss' AND table_name = '{table}')");

    private static Task<bool> ColumnExistsAsync(string connectionString, string column) =>
        AuditSchemaSql.ScalarAsync<bool>(connectionString,
            $"SELECT EXISTS (SELECT 1 FROM information_schema.columns WHERE table_schema = 'tadss' AND table_name = 'decision_executions' AND column_name = '{column}')");
}
