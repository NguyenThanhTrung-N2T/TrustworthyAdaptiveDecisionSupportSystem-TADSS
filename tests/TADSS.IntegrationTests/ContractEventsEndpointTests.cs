using System.Net;
using System.Text.Json.Nodes;
using FluentAssertions;
using Shared.DecisionContractSDK.Enums;
using TADSS.IntegrationTests.Infrastructure;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.IntegrationTests;

/// <summary>
/// CT-05: contract v3 thay hẳn v2 trên pipeline HTTP thật (PostgreSQL + Redis thật). <c>customer.history.events</c> hợp lệ được nhận, lưu và trả lại ở
/// chi tiết; sự kiện sai ⇒ 400 <c>VALIDATION_ERROR</c> problem+json; request kiểu v2 cũ (không có <c>events</c>) trên <c>/api/v3</c> cho đúng quyết
/// định và <c>request_hash</c> như trước v3 (lý lẽ tương thích); cùng khóa idempotency có và không có sự kiện ⇒ 409; đường dẫn <c>/api/v2</c> ⇒ 404 problem+json.
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class ContractEventsEndpointTests : DecisionApiTestBase
{
    /// <summary><c>request_hash</c> của request mẫu, ghim từ contract v2 (cùng giá trị với <c>RequestHasherTests</c>).</summary>
    private const string PreV3PinnedHash = "0ec760d298c84fe652cc148f66002da5a3f74a258a1f962fe1f90602ff23d36a";

    public ContractEventsEndpointTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    /// <summary>Sự kiện hợp lệ: 200, bản ghi lưu sự kiện trong <c>request_payload</c>, chi tiết trả lại đúng các sự kiện theo thứ tự.</summary>
    [Fact]
    [Trait("CatalogId", "CT-05")]
    public async Task PostDecision_ValidEvents_Returns200AndDetailEchoesEvents()
    {
        var response = await PostDecisionAsync(HistoryEventSamples.RequestWith(HistoryEventSamples.Valid), NewKey());

        response.Status.Should().Be(HttpStatusCode.OK);
        var row = (await ReadExecutionsAsync()).Should().ContainSingle().Subject;
        row.RequestHash.Should().NotBe(PreV3PinnedHash, "sự kiện là dữ liệu nghiệp vụ nên vào request_hash");
        var detail = await GetDecisionAsync(response.Result.DecisionId);
        detail.Status.Should().Be(HttpStatusCode.OK);
        var events = ContractSamples.Required(ContractSamples.Required(detail.Detail.Request.Customer.History).Events);
        events.Select(item => item.Type).Should().Equal(
            CustomerHistoryEventType.COMPLETED, CustomerHistoryEventType.NO_SHOW, CustomerHistoryEventType.LATE_CANCELLED);
        events[0].OccurredAt.Should().Be(new DateTimeOffset(2026, 11, 2, 20, 0, 0, TimeSpan.FromHours(7)));
        detail.Detail.Result.RiskAssessment.Should().BeNull();
    }

    /// <summary>Hai sự kiện cùng thời điểm (khác offset) được nhận.</summary>
    [Fact]
    [Trait("CatalogId", "CT-05")]
    public async Task PostDecision_SameInstantEvents_Returns200()
    {
        var body = HistoryEventSamples.RequestWith(("NO_SHOW", "2026-11-02T20:00:00+07:00"), ("COMPLETED", "2026-11-02T13:00:00Z"));

        var response = await PostDecisionAsync(body, NewKey());

        response.Status.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>Mọi vi phạm của sự kiện (thứ tự, số lượng, thời điểm, bộ đếm, loại lạ, thiếu offset, phần tử null) ⇒ 400 problem+json, không ghi audit.</summary>
    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData("wrong-order")]
    [InlineData("more-than-20")]
    [InlineData("equal-requested-at")]
    [InlineData("after-requested-at")]
    [InlineData("over-counter")]
    [InlineData("unknown-type")]
    [InlineData("no-offset")]
    [InlineData("null-element")]
    public async Task PostDecision_InvalidEvents_Returns400ValidationError_Theory(string scenario)
    {
        var body = scenario switch
        {
            "wrong-order" => HistoryEventSamples.RequestWith(("NO_SHOW", "2026-10-20T18:00:00+07:00"), ("COMPLETED", "2026-11-02T20:00:00+07:00")),
            "more-than-20" => HistoryEventSamples.RequestWith(Enumerable.Range(0, 21)
                .Select(i => ("COMPLETED", new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero).AddDays(-i).ToString("O")))
                .ToArray()),
            "equal-requested-at" => HistoryEventSamples.RequestWith(("COMPLETED", "2026-11-18T09:15:00+07:00")),
            "after-requested-at" => HistoryEventSamples.RequestWith(("COMPLETED", "2026-11-19T09:15:00+07:00")),
            "over-counter" => HistoryEventSamples.RequestWith(("NO_SHOW", "2026-10-20T18:00:00+07:00"), ("NO_SHOW", "2026-10-01T18:00:00+07:00")),
            "unknown-type" => HistoryEventSamples.RequestWith(("REFUNDED", "2026-11-02T20:00:00+07:00")),
            "no-offset" => HistoryEventSamples.RequestWith(("COMPLETED", "2026-11-02T20:00:00")),
            _ => HistoryEventSamples.RequestWithNode(new JsonArray(null, new JsonObject { ["type"] = "COMPLETED", ["occurredAt"] = "2026-11-02T20:00:00Z" }))
        };

        var response = await PostDecisionAsync(body, NewKey());

        response.Status.Should().Be(HttpStatusCode.BadRequest);
        response.ContentType.Should().Be("application/problem+json");
        response.Problem.GetProperty("code").GetString().Should().Be("VALIDATION_ERROR");
        (await ReadExecutionsAsync()).Should().BeEmpty();
    }

    /// <summary>
    /// Lý lẽ tương thích: request kiểu v2 (không có <c>events</c>), <c>events: null</c> và <c>events: []</c> trên <c>/api/v3</c> cho cùng quyết định như
    /// contract v2 (<c>APPROVED</c>, cọc 30% = 68.400) và cùng <c>request_hash</c> đã ghim từ v2.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "CT-05")]
    public async Task PostDecision_OldShapeAndEmptyEvents_SameDecisionAndPreV3Hash()
    {
        var oldShape = await PostDecisionAsync(DecisionRequests.Valid(), NewKey());
        var nullEvents = await PostDecisionAsync(HistoryEventSamples.RequestWithNode(null), NewKey());
        var emptyEvents = await PostDecisionAsync(HistoryEventSamples.RequestWithNode(new JsonArray()), NewKey());

        foreach (var response in new[] { oldShape, nullEvents, emptyEvents })
        {
            response.Status.Should().Be(HttpStatusCode.OK);
            response.Result.Status.Should().Be(DecisionStatus.APPROVED);
            var deposit = ContractSamples.Required(response.Result.Deposit);
            deposit.Rate.Should().Be(0.3m);
            deposit.Amount.Should().Be(68_400m);
            response.Result.ReasonCode.Should().Be(oldShape.Result.ReasonCode);
            response.Result.RiskAssessment.Should().BeNull();
        }

        (await ReadExecutionsAsync()).Should().HaveCount(3).And.OnlyContain(row => row.RequestHash == PreV3PinnedHash);
    }

    /// <summary>Cùng khóa idempotency: kiểu cũ rồi <c>events: []</c> là cùng nội dung nghiệp vụ (trả lại bản đã lưu); thêm sự kiện là nội dung khác ⇒ 409.</summary>
    [Fact]
    [Trait("CatalogId", "CT-05")]
    public async Task PostDecision_SameKeyWithAndWithoutEvents_Returns409()
    {
        var key = NewKey();

        var first = await PostDecisionAsync(DecisionRequests.Valid(), key);
        var replay = await PostDecisionAsync(HistoryEventSamples.RequestWithNode(new JsonArray()), key);
        var withEvents = await PostDecisionAsync(HistoryEventSamples.RequestWith(HistoryEventSamples.Valid), key);

        first.Status.Should().Be(HttpStatusCode.OK);
        replay.Status.Should().Be(HttpStatusCode.OK);
        replay.Bytes.Should().Equal(first.Bytes);
        withEvents.Status.Should().Be(HttpStatusCode.Conflict);
        withEvents.Problem.GetProperty("code").GetString().Should().Be("IDEMPOTENCY_KEY_REUSE");
        (await ReadExecutionsAsync()).Should().ContainSingle();
    }

    /// <summary>Đường dẫn của contract đã gỡ (v2, v1) ⇒ 404 problem+json <c>DECISION_NOT_FOUND</c> như mọi đường dẫn quyết định không khớp; không ghi audit.</summary>
    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData("POST", "/api/v2/decisions")]
    [InlineData("GET", "/api/v2/decisions/0f9c7e5a-0000-4000-8000-00000000d001")]
    [InlineData("GET", "/api/v2/decisions/pending-approvals?branchId=1f2e3d4c-0000-4000-8000-000000000001")]
    [InlineData("POST", "/api/v2/decisions/0f9c7e5a-0000-4000-8000-00000000d001/override")]
    [InlineData("POST", "/api/v2/decisions/0f9c7e5a-0000-4000-8000-00000000d001/outcome")]
    [InlineData("POST", "/api/v1/decisions")]
    public async Task RetiredVersionRoute_Returns404ProblemDetails_Theory(string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method == "POST")
        {
            request.Headers.Add("X-Idempotency-Key", NewKey());
            request.Content = new StringContent(DecisionRequests.Valid(), System.Text.Encoding.UTF8, "application/json");
        }

        using var response = await Api.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/problem+json");
        using var problem = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        problem.RootElement.GetProperty("code").GetString().Should().Be("DECISION_NOT_FOUND");
        (await ReadExecutionsAsync()).Should().BeEmpty();
    }
}
