using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using TADSS.Application.Decisions;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Application.Decisions;

/// <summary>
/// CT-05 / INV-3: <c>request_hash</c> với <c>customer.history.events</c> của contract v3 — request kiểu v2 cũ (không có <c>events</c>),
/// <c>events: null</c> và <c>events: []</c> cho đúng hash ghim từ trước v3 (lý lẽ tương thích); có sự kiện thì sự kiện vào hash, chuẩn hóa
/// về UTC (offset khác, cùng instant ⇒ cùng hash) và hai sự kiện cùng thời điểm đổi chỗ không đổi hash.
/// </summary>
public class RequestHasherEventsTests
{
    /// <summary>Hash ghim của mẫu §3.3 từ contract v2 (cùng giá trị với <c>RequestHasherTests</c>); v3 không được làm lệch.</summary>
    private const string PreV3PinnedHash = "0ec760d298c84fe652cc148f66002da5a3f74a258a1f962fe1f90602ff23d36a";

    /// <summary>Canonical dựng tay của mẫu §3.3 kèm hai sự kiện (đã sắp: thời điểm giảm dần, cùng thời điểm thì theo tên loại).</summary>
    private const string CanonicalWithEvents =
        "{\"reservationId\":\"5b0a6f0e-7c0d-4a0e-9a64-0c2e7f1b9a11\","
        + "\"branchId\":\"1f2e3d4c-0000-4000-8000-000000000001\","
        + "\"branchTimeZone\":\"Asia/Ho_Chi_Minh\","
        + "\"items\":[{\"resourceId\":\"c0a8012e-0000-4000-8000-0000000000aa\","
        + "\"resourceTypeId\":\"c0a8012e-0000-4000-8000-0000000000bb\","
        + "\"startTime\":\"2026-11-20T11:00:00Z\",\"endTime\":\"2026-11-20T13:00:00Z\",\"price\":\"240000\"}],"
        + "\"customer\":{\"isGuest\":false,\"customerId\":\"9d3f1c2a-0000-4000-8000-000000000123\","
        + "\"tier\":\"GOLD\",\"memberSince\":\"2025-03-14T01:00:00Z\","
        + "\"history\":{\"completedCount\":\"12\",\"noShowCount\":\"1\",\"cancelledCount\":\"2\","
        + "\"lateCancelledCount\":\"1\",\"paymentExpiredCount\":\"0\",\"lastCompletedAt\":\"2026-11-02T13:00:00Z\","
        + "\"events\":[{\"type\":\"COMPLETED\",\"occurredAt\":\"2026-11-02T13:00:00Z\"},"
        + "{\"type\":\"NO_SHOW\",\"occurredAt\":\"2026-11-02T13:00:00Z\"}]}},"
        + "\"totalPrice\":\"228000\",\"currency\":\"VND\",\"channel\":\"ONLINE\"}";

    private static string Hash(string requestJson) => RequestHasher.ComputeHash(ContractSamples.DeserializeRequest(requestJson));

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData("absent")]
    [InlineData("null")]
    [InlineData("empty")]
    public void ComputeHash_NoEvents_EqualsPreV3PinnedHash_Theory(string shape)
    {
        var json = shape switch
        {
            "absent" => ContractSamples.RequestJson,
            "null" => HistoryEventSamples.RequestWithNode(null),
            _ => HistoryEventSamples.RequestWithNode(new JsonArray())
        };

        Hash(json).Should().Be(PreV3PinnedHash);
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void ComputeHash_WithEvents_EqualsHandBuiltCanonical()
    {
        var expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(CanonicalWithEvents))).ToLowerInvariant();

        var hash = Hash(HistoryEventSamples.RequestWith(("NO_SHOW", "2026-11-02T20:00:00+07:00"), ("COMPLETED", "2026-11-02T13:00:00Z")));

        hash.Should().Be(expected).And.NotBe(PreV3PinnedHash);
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void ComputeHash_SameInstantDifferentOffset_IsEqual()
    {
        var withOffset = Hash(HistoryEventSamples.RequestWith(("COMPLETED", "2026-11-02T20:00:00+07:00")));
        var utc = Hash(HistoryEventSamples.RequestWith(("COMPLETED", "2026-11-02T13:00:00Z")));

        withOffset.Should().Be(utc);
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void ComputeHash_SwappedEqualInstantEvents_IsEqual()
    {
        var first = Hash(HistoryEventSamples.RequestWith(("COMPLETED", "2026-11-02T13:00:00Z"), ("NO_SHOW", "2026-11-02T13:00:00Z")));
        var swapped = Hash(HistoryEventSamples.RequestWith(("NO_SHOW", "2026-11-02T13:00:00Z"), ("COMPLETED", "2026-11-02T13:00:00Z")));

        first.Should().Be(swapped);
    }

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData("other-type")]
    [InlineData("other-time")]
    [InlineData("extra-event")]
    public void ComputeHash_DifferentEvents_ChangesHash_Theory(string scenario)
    {
        var baseline = Hash(HistoryEventSamples.RequestWith(("COMPLETED", "2026-11-02T13:00:00Z")));

        var changed = scenario switch
        {
            "other-type" => Hash(HistoryEventSamples.RequestWith(("NO_SHOW", "2026-11-02T13:00:00Z"))),
            "other-time" => Hash(HistoryEventSamples.RequestWith(("COMPLETED", "2026-11-02T13:00:01Z"))),
            _ => Hash(HistoryEventSamples.RequestWith(("COMPLETED", "2026-11-02T13:00:00Z"), ("COMPLETED", "2026-11-01T13:00:00Z")))
        };

        changed.Should().NotBe(baseline);
    }
}
