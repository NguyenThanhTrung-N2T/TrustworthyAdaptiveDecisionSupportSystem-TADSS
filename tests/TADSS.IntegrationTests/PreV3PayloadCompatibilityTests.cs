using System.Net;
using System.Text.Json;
using FluentAssertions;
using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.Enums;
using TADSS.IntegrationTests.Infrastructure;
using TADSS.IntegrationTests.Migrations;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.IntegrationTests;

/// <summary>
/// CT-05: bản ghi audit ghi trước v3 (<c>response_payload</c> không có khóa <c>riskAssessment</c>) vẫn phục vụ đúng contract v3 — replay cùng
/// khóa idempotency và <c>GET</c> chi tiết đều trả <c>"riskAssessment": null</c>, hợp lệ theo schema v3 (kiểm sẵn trong
/// <see cref="DecisionApiTestBase.PostDecisionAsync"/> / <see cref="DecisionApiTestBase.GetDecisionAsync"/>), không chạy lại strategy.
/// Dòng được chèn bằng SQL thuần vì bảng audit là append-only (không sửa được dòng do runtime ghi).
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class PreV3PayloadCompatibilityTests : DecisionApiTestBase
{
    /// <summary><c>request_hash</c> của request mẫu, ghim từ contract v2.</summary>
    private const string PreV3PinnedHash = "0ec760d298c84fe652cc148f66002da5a3f74a258a1f962fe1f90602ff23d36a";

    public PreV3PayloadCompatibilityTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public async Task StoredPreV3Payload_ReplayAndDetail_EmitNullRiskAssessment()
    {
        var key = NewKey();
        var decisionId = Guid.NewGuid();
        var request = ContractSamples.DeserializeRequest(DecisionRequests.Valid());
        var preV3Response = ContractSamples.MutateResult(root =>
        {
            root.Remove("riskAssessment");
            root["decisionId"] = decisionId.ToString();
        });
        preV3Response.Should().NotContain("riskAssessment", "dòng mô phỏng payload ghi trước v3");
        var row = AuditSchemaSql.ValidExecution(decisionId);
        row["reservation_id"] = request.ReservationId;
        row["branch_id"] = request.BranchId;
        row["strategy_name"] = "MockAlternativeDecisionStrategy";
        row["strategy_version"] = "2.0.0";
        row["reason_code"] = "PEAK_HOUR_DEPOSIT";
        row["deposit_rate"] = 0.5m;
        row["deposit_amount"] = 114_000m;
        row["request_hash"] = PreV3PinnedHash;
        row["request_payload"] = JsonSerializer.Serialize(request, TadssJson.Options);
        row["response_payload"] = preV3Response;
        row["idempotency_key"] = key;
        row["created_at"] = InitialInstant;
        await AuditSchemaSql.InsertAsync(ConnectionString, AuditSchemaSql.Executions, row);

        var replay = await PostDecisionAsync(DecisionRequests.Valid(), key);
        var detail = await GetDecisionAsync(decisionId);

        replay.Status.Should().Be(HttpStatusCode.OK);
        replay.Result.DecisionId.Should().Be(decisionId);
        replay.Result.Status.Should().Be(DecisionStatus.APPROVED);
        replay.Result.RiskAssessment.Should().BeNull();
        replay.Body.Should().Contain("\"riskAssessment\":null");
        detail.Status.Should().Be(HttpStatusCode.OK);
        detail.Detail.Result.RiskAssessment.Should().BeNull();
        detail.Body.Should().Contain("\"riskAssessment\":null");
        (await ReadExecutionsAsync()).Should().ContainSingle("replay trả bản đã lưu, không ghi thêm dòng");
    }
}
