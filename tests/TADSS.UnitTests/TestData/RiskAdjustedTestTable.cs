using TADSS.Runtime.Api.Composition;

namespace TADSS.UnitTests.TestData;

/// <summary>
/// Section <c>Tadss:Strategies:RiskAdjusted</c> nhỏ, hợp lệ cho host test dựng cấu hình trong bộ nhớ (không nạp <c>appsettings.json</c>):
/// RiskAdjusted không có bảng mặc định nên thiếu section thì registry không dựng được. Một bảng VND, bộ đếm của miền SmashCourt,
/// ô gốc 100 / 25, bốn ô đặt trước rỗng. Không dùng để kiểm số liệu cọc (số kỳ vọng lấy từ bảng thật và file vector).
/// </summary>
internal static class RiskAdjustedTestTable
{
    /// <summary>Id bảng của section thử.</summary>
    public const string TableId = "test-v1";

    /// <summary>Các cặp khóa/giá trị để thêm vào <c>AddInMemoryCollection</c>.</summary>
    public static IReadOnlyList<KeyValuePair<string, string?>> Settings { get; } = Build();

    private static KeyValuePair<string, string?>[] Build()
    {
        var section = StrategyRegistrations.RiskAdjustedSectionName;
        var table = $"{section}:Tables:{TableId}";
        var pairs = new List<(string Key, string Value)>
        {
            ($"{section}:ActiveTable", TableId),
            ($"{table}:Currency", "VND"),
            ($"{table}:LossCounters:0", "NoShow"),
            ($"{table}:LossCounters:1", "LateCancelled"),
            ($"{table}:ExposureCounters:0", "Completed"),
            ($"{table}:ExposureCounters:1", "NoShow"),
            ($"{table}:ExposureCounters:2", "Cancelled"),
            ($"{table}:ExposureCounters:3", "LateCancelled"),
            ($"{table}:Root:N", "100"),
            ($"{table}:Root:K", "25"),
        };
        foreach (var cell in new[] { "Days0To7", "Days8To30", "Days31To90", "Days91To180" })
        {
            pairs.Add(($"{table}:LeadTimeCells:{cell}:N", "0"));
            pairs.Add(($"{table}:LeadTimeCells:{cell}:K", "0"));
        }

        return pairs.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value)).ToArray();
    }
}
