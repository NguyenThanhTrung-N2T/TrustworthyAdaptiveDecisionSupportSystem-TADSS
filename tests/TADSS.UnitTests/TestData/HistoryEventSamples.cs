using System.Text.Json.Nodes;

namespace TADSS.UnitTests.TestData;

/// <summary>
/// Dựng request mẫu (<see cref="ContractSamples.RequestJson"/>) kèm <c>customer.history.events</c> của contract v3. Lịch sử mẫu có
/// <c>completedCount</c> 12, <c>noShowCount</c> 1, <c>cancelledCount</c> 2, <c>lateCancelledCount</c> 1, <c>paymentExpiredCount</c> 0;
/// <c>requestedAt</c> là <c>2026-11-18T09:15:00+07:00</c>.
/// </summary>
internal static class HistoryEventSamples
{
    /// <summary>Ba sự kiện hợp lệ, mới nhất trước, mỗi loại không vượt bộ đếm.</summary>
    public static readonly (string Type, string OccurredAt)[] Valid =
    [
        ("COMPLETED", "2026-11-02T20:00:00+07:00"),
        ("NO_SHOW", "2026-10-20T18:00:00+07:00"),
        ("LATE_CANCELLED", "2026-09-01T10:00:00Z")
    ];

    /// <summary>Request mẫu với danh sách sự kiện cho trước (thứ tự giữ nguyên).</summary>
    public static string RequestWith(params (string Type, string OccurredAt)[] events) =>
        ContractSamples.MutateRequest(root => History(root)["events"] = ToArray(events));

    /// <summary>Request mẫu với nút <c>events</c> tùy ý (vd. <c>[]</c>, <c>null</c>, phần tử sai hình thức).</summary>
    public static string RequestWithNode(JsonNode? events) =>
        ContractSamples.MutateRequest(root => History(root)["events"] = events);

    /// <summary>Mảng JSON sự kiện từ các cặp (loại, thời điểm).</summary>
    public static JsonArray ToArray(IEnumerable<(string Type, string OccurredAt)> events) =>
        new(events.Select(item => (JsonNode)new JsonObject { ["type"] = item.Type, ["occurredAt"] = item.OccurredAt }).ToArray());

    /// <summary>Nút <c>customer.history</c> của request mẫu.</summary>
    public static JsonObject History(JsonObject root) =>
        ContractSamples.Object(ContractSamples.Object(root["customer"])["history"]);
}
