using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.DTOs.Decisions;
using Shared.DecisionContractSDK.Enums;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Sdk.Contracts;

/// <summary>
/// CT-05: JSON schema v3 khớp DTO ở hai phần mới — <c>customer.history.events</c> (request và bản sao request trong chi tiết) và
/// <c>riskAssessment</c> (response và kết quả trong chi tiết): payload hợp lệ được nhận, payload sai bị từ chối, và payload do SDK
/// serialize đi qua schema.
/// </summary>
public class HistoryEventsAndRiskSchemaTests
{
    private const string RequestSchema = "decision-request.schema.json";
    private const string ResultSchema = "decision-result.schema.json";
    private const string DetailSchema = "decision-detail.schema.json";

    private const string RiskJson =
        "{\"baseDepositRate\":0.3,\"riskScore\":0.42,\"adverseCount\":2,\"settledCount\":14,"
        + "\"lastAdverseAt\":\"2026-10-20T18:00:00+07:00\",\"completionsToBaseRate\":6}";

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData("old-shape")]
    [InlineData("null")]
    [InlineData("empty")]
    [InlineData("valid")]
    public void RequestSchema_AcceptedEventShapes_AreValid_Theory(string shape)
    {
        var json = shape switch
        {
            "old-shape" => ContractSamples.RequestJson,
            "null" => HistoryEventSamples.RequestWithNode(null),
            "empty" => HistoryEventSamples.RequestWithNode(new JsonArray()),
            _ => HistoryEventSamples.RequestWith(HistoryEventSamples.Valid)
        };

        AssertValid(RequestSchema, json, expected: true);
    }

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData("{\"type\":\"REFUNDED\",\"occurredAt\":\"2026-11-02T20:00:00+07:00\"}")]
    [InlineData("{\"type\":\"COMPLETED\",\"occurredAt\":\"2026-11-02T20:00:00\"}")]
    [InlineData("{\"type\":\"COMPLETED\"}")]
    [InlineData("{\"type\":\"COMPLETED\",\"occurredAt\":\"2026-11-02T20:00:00Z\",\"bookingId\":\"x\"}")]
    public void RequestSchema_MalformedEvent_IsInvalid(string eventJson)
    {
        AssertValid(RequestSchema, HistoryEventSamples.RequestWithNode(new JsonArray(JsonNode.Parse(eventJson))), expected: false);
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void RequestSchema_MoreThan20Events_IsInvalid()
    {
        var events = Enumerable.Range(0, 21).Select(i => ("COMPLETED", new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero).AddDays(-i).ToString("O")));

        AssertValid(RequestSchema, HistoryEventSamples.RequestWithNode(HistoryEventSamples.ToArray(events)), expected: false);
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void RequestSchema_SdkSerializedRequestWithEvents_IsValid()
    {
        var dto = ContractSamples.DeserializeRequest(HistoryEventSamples.RequestWith(HistoryEventSamples.Valid));

        var json = JsonSerializer.Serialize(dto, TadssJson.Options);

        json.Should().Contain("\"events\":[{\"type\":\"COMPLETED\"");
        AssertValid(RequestSchema, json, expected: true);
    }

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData("approved-with-risk", true)]
    [InlineData("approved-null-risk", true)]
    [InlineData("missing-risk", false)]
    [InlineData("need-approval-with-risk", false)]
    [InlineData("rejected-with-risk", false)]
    [InlineData("completions-over-50", false)]
    [InlineData("risk-score-over-1", false)]
    [InlineData("risk-missing-field", false)]
    [InlineData("risk-extra-field", false)]
    public void ResultSchema_RiskAssessment_Theory(string scenario, bool expected)
    {
        var json = ContractSamples.MutateResult(root =>
        {
            switch (scenario)
            {
                case "approved-with-risk": root["riskAssessment"] = JsonNode.Parse(RiskJson); break;
                case "approved-null-risk": break;
                case "missing-risk": root.Remove("riskAssessment"); break;
                case "need-approval-with-risk":
                    root["status"] = "NEED_APPROVAL"; root["deposit"] = null; root["approvalExpiresAt"] = "2026-11-18T02:45:00Z";
                    root["riskAssessment"] = JsonNode.Parse(RiskJson); break;
                case "rejected-with-risk":
                    root["status"] = "REJECTED"; root["deposit"] = null; root["riskAssessment"] = JsonNode.Parse(RiskJson); break;
                default: root["riskAssessment"] = MutateRisk(scenario); break;
            }
        });

        AssertValid(ResultSchema, json, expected);
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void ResultSchema_SdkSerializedResultWithRisk_IsValid()
    {
        var dto = JsonSerializer.Deserialize<DecisionResultDto>(
            ContractSamples.MutateResult(root => root["riskAssessment"] = JsonNode.Parse(RiskJson)), TadssJson.Options)
            ?? throw new InvalidOperationException("Deserialize trả null.");

        ContractSamples.Required(dto.RiskAssessment).CompletionsToBaseRate.Should().Be(6);
        dto.Status.Should().Be(DecisionStatus.APPROVED);
        AssertValid(ResultSchema, JsonSerializer.Serialize(dto, TadssJson.Options), expected: true);
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void DetailSchema_RequestEventsAndResultRisk_IsValid()
    {
        var root = ContractSamples.Object(JsonNode.Parse(DecisionDetailSchemaTests.DetailJson));
        root["request"] = JsonNode.Parse(HistoryEventSamples.RequestWith(HistoryEventSamples.Valid));
        var result = ContractSamples.Object(root["result"]);

        AssertValid(DetailSchema, root.ToJsonString(), expected: true);
        result["riskAssessment"] = JsonNode.Parse(RiskJson);
        AssertValid(DetailSchema, root.ToJsonString(), expected: true);
        result.Remove("riskAssessment");
        AssertValid(DetailSchema, root.ToJsonString(), expected: false);
    }

    private static JsonNode MutateRisk(string scenario)
    {
        var risk = ContractSamples.Object(JsonNode.Parse(RiskJson));
        switch (scenario)
        {
            case "completions-over-50": risk["completionsToBaseRate"] = 51; break;
            case "risk-score-over-1": risk["riskScore"] = 1.01; break;
            case "risk-missing-field": risk.Remove("settledCount"); break;
            default: risk["extra"] = 1; break;
        }

        return risk;
    }

    private static void AssertValid(string schema, string json, bool expected)
    {
        var results = ContractSchemas.Evaluate(schema, json);
        results.IsValid.Should().Be(expected, ContractSchemas.Describe(results));
    }
}
