using System.Globalization;
using System.Text.RegularExpressions;
using TADSS.Policy.Facts;

namespace TADSS.Policy.Engine;

/// <summary>
/// Thay chỗ giữ <c>{trường}</c> trong lý do bằng giá trị của request: số tiền / số đếm dạng <c>#,0.##</c> (văn hóa bất biến, giống
/// <c>DefaultDecisionStrategy</c>), trường tỷ lệ dạng phần trăm <c>0.##%</c>, đúng / sai thành "có" / "không", thiếu dữ liệu thành
/// "không có". Chỗ giữ không thuộc danh mục được giữ nguyên (bộ kiểm đã chặn ở file).
/// </summary>
public static partial class ReasonTemplate
{
    private static readonly HashSet<string> RateFields = new(StringComparer.Ordinal) { FieldCatalog.DemandOccupancyRate };

    /// <summary>Dựng lý do cho một request.</summary>
    /// <param name="template">Lý do có chỗ giữ.</param>
    /// <param name="facts">Các trường của request.</param>
    public static string Render(string template, PolicyFacts facts)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(facts);

        return Placeholder().Replace(template, match =>
        {
            var path = match.Groups["field"].Value;
            return facts.TryGet(path, out var value) ? Format(path, value) : match.Value;
        });
    }

    private static string Format(string path, FieldValue value)
    {
        if (value.IsNull)
        {
            return "không có";
        }

        return value.Type switch
        {
            FieldType.Number when RateFields.Contains(path) =>
                ((value.Number ?? 0m) * 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%",
            FieldType.Number => (value.Number ?? 0m).ToString("#,0.##", CultureInfo.InvariantCulture),
            FieldType.Bool => value.Bool == true ? "có" : "không",
            _ => value.Text ?? string.Empty
        };
    }

    [GeneratedRegex(@"\{(?<field>[^{}]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
