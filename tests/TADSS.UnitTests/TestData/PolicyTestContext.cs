using System.Text;
using System.Text.Json.Nodes;
using TADSS.Policy;
using TADSS.Policy.Documents;
using TADSS.Policy.Facts;
using TADSS.Policy.Parsing;

namespace TADSS.UnitTests.TestData;

/// <summary>Ngữ cảnh đọc và file chính sách tối thiểu dùng chung cho test bộ máy chính sách.</summary>
internal static class PolicyTestContext
{
    /// <summary>Khóa metadata mẫu (<c>market_segment</c> chuỗi, <c>party_size</c> số).</summary>
    public static readonly IReadOnlyDictionary<string, FieldType> SampleMetadataKeys = new Dictionary<string, FieldType>
    {
        ["market_segment"] = FieldType.Text,
        ["party_size"] = FieldType.Number
    };

    /// <summary>Ngữ cảnh mặc định: metadata khai báo tùy chọn, mã lý do có sẵn cộng mã thêm.</summary>
    public static PolicyParseContext Default(IReadOnlyDictionary<string, FieldType>? metadataKeys = null, params string[] extraReasonCodes) =>
        new(metadataKeys ?? new Dictionary<string, FieldType>(),
            PolicyReasonCodes.BuiltIn.Concat(extraReasonCodes).ToHashSet(StringComparer.Ordinal));

    /// <summary>
    /// File hợp lệ tối thiểu: một cổng duyệt giá trị lớn, hai luật cơ sở (khách vãng lai, luật cuối không điều kiện),
    /// không điều chỉnh, giới hạn [0, 1].
    /// </summary>
    public static JsonObject MinimalJson() => JsonNode.Parse("""
        {
          "schemaVersion": 1,
          "name": "test-policy",
          "version": "1.0.0",
          "currency": "VND",
          "rejectGates": [],
          "approvalGates": [
            { "name": "high-value", "when": { "field": "totalPrice", "op": ">=", "value": 2000000 },
              "reasonCode": "HIGH_VALUE_REVIEW", "reason": "Đơn {totalPrice} {currency} cần duyệt.",
              "recommendations": [ { "type": "REQUIRE_APPROVAL", "text": "Manager xem xét." } ] }
          ],
          "base": [
            { "name": "guest", "when": { "field": "customer.isGuest", "op": "==", "value": true }, "rate": 0.5,
              "reasonCode": "TIER_DEPOSIT", "reason": "Khách vãng lai." },
            { "name": "fallback", "rate": 0.3, "reasonCode": "TIER_DEPOSIT", "reason": "Mặc định." }
          ],
          "adjustments": [],
          "bounds": { "floor": 0, "ceiling": 1 }
        }
        """) as JsonObject ?? throw new InvalidOperationException("File mẫu không phải object.");

    /// <summary>Đọc một file chính sách dạng <see cref="JsonNode"/>.</summary>
    public static PolicyDocument Parse(JsonNode json, PolicyParseContext? context = null) =>
        PolicyDocumentParser.Parse(Encoding.UTF8.GetBytes(json.ToJsonString()), context ?? Default());

    /// <summary>Đọc một file chính sách dạng chuỗi.</summary>
    public static PolicyDocument Parse(string json, PolicyParseContext? context = null) =>
        PolicyDocumentParser.Parse(Encoding.UTF8.GetBytes(json), context ?? Default());

    /// <summary>File tối thiểu với điều kiện của cổng duyệt đầu tiên thay bằng <paramref name="conditionJson"/>.</summary>
    public static JsonObject WithGateCondition(string conditionJson)
    {
        var json = MinimalJson();
        Item(json, "approvalGates", 0)["when"] = JsonNode.Parse(conditionJson);
        return json;
    }

    /// <summary>Phần tử thứ <paramref name="index"/> của mảng <paramref name="section"/> trong file.</summary>
    public static JsonObject Item(JsonObject json, string section, int index) =>
        json[section]?[index] as JsonObject ?? throw new InvalidOperationException($"Không có {section}[{index}].");

    /// <summary>File tối thiểu thêm một điều chỉnh khớp mọi đơn có <c>op</c>/<c>value</c> cho trước.</summary>
    public static JsonObject WithAdjustment(string op, decimal value)
    {
        var json = MinimalJson();
        json["adjustments"] = new JsonArray(new JsonObject
        {
            ["name"] = "adjust",
            ["when"] = JsonNode.Parse("""{ "field": "isPeak", "op": "==", "value": false }"""),
            ["op"] = op,
            ["value"] = value,
            ["reasonCode"] = "OFF_PEAK_DEPOSIT",
            ["reason"] = "Điều chỉnh."
        });
        return json;
    }
}
