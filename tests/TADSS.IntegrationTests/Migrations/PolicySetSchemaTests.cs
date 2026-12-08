using FluentAssertions;
using Npgsql;
using TADSS.IntegrationTests.Infrastructure;
using Xunit;

namespace TADSS.IntegrationTests.Migrations;

/// <summary>
/// IT-16 (Epic 6D, K7): schema của <c>tadss.policy_sets</c> và năm cột nguồn gốc trên <c>decision_executions</c> trên PostgreSQL thật —
/// <c>policy_sets</c> append-only như ba bảng audit (trigger <c>trg_ps_*</c>, SqlState <c>P0001</c>), unique theo băm nội dung,
/// <c>ck_de_experiment</c> (nhánh đi cùng mã thí nghiệm, thí nghiệm cần bộ chính sách) và khóa ngoại <c>policy_set_id</c>.
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class PolicySetSchemaTests : IntegrationTestBase
{
    private const string RaiseExceptionSqlState = "P0001";
    private const string FeatureNotSupportedSqlState = "0A000";
    private const string CheckViolation = "23514";
    private const string ForeignKeyViolation = "23503";
    private const string UniqueViolation = "23505";

    public PolicySetSchemaTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    [Theory]
    [Trait("CatalogId", "IT-16")]
    [InlineData("UPDATE tadss.policy_sets SET set_version = 'changed'")]
    [InlineData("DELETE FROM tadss.policy_sets")]
    [InlineData("TRUNCATE TABLE tadss.policy_sets CASCADE")]
    public async Task AppendOnly_UpdateDeleteTruncatePolicySets_Rejected_Theory(string statement)
    {
        await AuditSchemaSql.InsertValidPolicySetAsync(ConnectionString);
        var before = await AuditSchemaSql.TableContentAsync(ConnectionString, AuditSchemaSql.PolicySets);

        var act = () => AuditSchemaSql.ExecuteAsync(ConnectionString, statement);

        var exception = (await act.Should().ThrowAsync<PostgresException>()).Which;
        exception.SqlState.Should().Be(RaiseExceptionSqlState);
        exception.MessageText.Should().Contain("append-only").And.Contain("policy_sets");
        (await AuditSchemaSql.TableContentAsync(ConnectionString, AuditSchemaSql.PolicySets)).Should().Be(before, "dữ liệu không được đổi");
    }

    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task AppendOnly_TruncatePolicySetsWithoutCascade_Rejected()
    {
        await AuditSchemaSql.InsertValidPolicySetAsync(ConnectionString);

        var act = () => AuditSchemaSql.ExecuteAsync(ConnectionString, "TRUNCATE TABLE tadss.policy_sets");

        // decision_executions tham chiếu policy_sets nên PostgreSQL từ chối trước cả trigger
        var exception = (await act.Should().ThrowAsync<PostgresException>()).Which;
        exception.SqlState.Should().Be(FeatureNotSupportedSqlState);
        (await AuditSchemaSql.ScalarAsync<int>(ConnectionString, $"SELECT count(*) FROM {AuditSchemaSql.PolicySets}")).Should().Be(1);
    }

    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task UniqueContentSha256_DuplicateRow_Rejected()
    {
        var first = AuditSchemaSql.ValidPolicySet();
        await AuditSchemaSql.InsertAsync(ConnectionString, AuditSchemaSql.PolicySets, first);
        var duplicate = AuditSchemaSql.ValidPolicySet();
        duplicate["content_sha256"] = first["content_sha256"];

        var act = () => AuditSchemaSql.InsertAsync(ConnectionString, AuditSchemaSql.PolicySets, duplicate);

        var exception = (await act.Should().ThrowAsync<PostgresException>()).Which;
        exception.SqlState.Should().Be(UniqueViolation);
        exception.ConstraintName.Should().Be("uq_policy_sets_content_sha256");
    }

    [Theory]
    [Trait("CatalogId", "IT-16")]
    [InlineData(false, null, "arm-a")]
    [InlineData(true, null, "arm-a")]
    [InlineData(true, "exp-1", null)]
    [InlineData(false, "exp-1", "arm-a")]
    public async Task ExperimentCheck_InvalidProvenance_Rejected_Theory(bool withPolicySet, string? experimentId, string? arm)
    {
        var row = AuditSchemaSql.ValidExecution();
        row["policy_set_id"] = withPolicySet ? await AuditSchemaSql.InsertValidPolicySetAsync(ConnectionString) : null;
        row["experiment_id"] = experimentId;
        row["arm"] = arm;

        var act = () => AuditSchemaSql.InsertAsync(ConnectionString, AuditSchemaSql.Executions, row);

        var exception = (await act.Should().ThrowAsync<PostgresException>()).Which;
        exception.SqlState.Should().Be(CheckViolation);
        exception.ConstraintName.Should().Be("ck_de_experiment");
    }

    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task ForeignKey_UnknownPolicySet_Rejected()
    {
        var row = AuditSchemaSql.ValidExecution();
        row["policy_set_id"] = Guid.NewGuid();

        var act = () => AuditSchemaSql.InsertAsync(ConnectionString, AuditSchemaSql.Executions, row);

        var exception = (await act.Should().ThrowAsync<PostgresException>()).Which;
        exception.SqlState.Should().Be(ForeignKeyViolation);
        exception.ConstraintName.Should().Be("fk_decision_executions_policy_set_id");
    }

    [Theory]
    [Trait("CatalogId", "IT-16")]
    [InlineData(false, null, null)]
    [InlineData(true, null, null)]
    [InlineData(true, "exp-1", "arm-a")]
    public async Task ExperimentCheck_ValidProvenance_Accepted_Theory(bool withPolicySet, string? experimentId, string? arm)
    {
        var row = AuditSchemaSql.ValidExecution();
        row["policy_set_id"] = withPolicySet ? await AuditSchemaSql.InsertValidPolicySetAsync(ConnectionString) : null;
        row["experiment_id"] = experimentId;
        row["arm"] = arm;

        await AuditSchemaSql.InsertAsync(ConnectionString, AuditSchemaSql.Executions, row);

        (await AuditSchemaSql.ScalarAsync<int>(ConnectionString, $"SELECT count(*) FROM {AuditSchemaSql.Executions}")).Should().Be(1);
    }
}
