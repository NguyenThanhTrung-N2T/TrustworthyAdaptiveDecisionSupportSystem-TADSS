using System.Text.Json;
using TADSS.Policy.Validation;

namespace TADSS.Policy.Parsing;

/// <summary>
/// Đọc <see cref="JsonElement"/> của file chính sách và gom lỗi kèm đường dẫn JSON thay vì ném ngay: khóa lạ, khóa lặp,
/// thiếu khóa bắt buộc, sai kiểu. Khóa của đợt B (<c>risk</c>, <c>riskModel</c>, <c>allowRiskDiscount</c>) báo lỗi riêng ở mọi cấp.
/// </summary>
internal sealed class PolicyJsonReader
{
    /// <summary>Lỗi khi file dùng phần của đợt B (C2, D-B).</summary>
    public const string StageBMessage = "Thuộc đợt B (rủi ro học từ outcome), chưa hỗ trợ ở đợt A.";

    private static readonly HashSet<string> StageBKeys = new(StringComparer.Ordinal) { "risk", "riskModel", "allowRiskDiscount" };

    /// <summary>Các lỗi đã gom.</summary>
    public List<PolicyValidationError> Errors { get; } = [];

    /// <summary>Ghi một lỗi.</summary>
    public void Error(string path, string message) => Errors.Add(new PolicyValidationError(path, message));

    /// <summary>Đường dẫn của khóa con.</summary>
    public static string Child(string path, string key) => $"{path}.{key}";

    /// <summary>Đường dẫn của phần tử mảng.</summary>
    public static string Index(string path, int index) => $"{path}[{index}]";

    /// <summary>Kiểm phần tử là object, chỉ có khóa trong <paramref name="allowed"/>, không lặp khóa, đủ khóa bắt buộc.</summary>
    /// <returns><c>true</c> khi phần tử là object (dù có lỗi khóa) để đọc tiếp và gom thêm lỗi.</returns>
    public bool Object(JsonElement element, string path, IReadOnlyCollection<string> allowed, IReadOnlyCollection<string> required)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            Error(path, "Phải là object.");
            return false;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            var childPath = Child(path, property.Name);
            if (!seen.Add(property.Name))
            {
                Error(childPath, "Khóa bị lặp.");
            }
            else if (StageBKeys.Contains(property.Name))
            {
                Error(childPath, StageBMessage);
            }
            else if (!allowed.Contains(property.Name))
            {
                Error(childPath, $"Khóa không được hỗ trợ; chỉ dùng: {string.Join(", ", allowed)}.");
            }
        }

        foreach (var key in required.Where(key => !element.TryGetProperty(key, out _)))
        {
            Error(Child(path, key), "Thiếu khóa bắt buộc.");
        }

        return true;
    }

    /// <summary>Đọc chuỗi; null khi thiếu khóa (lỗi thiếu đã do <see cref="Object"/> báo) hoặc sai kiểu.</summary>
    public string? String(JsonElement obj, string key, string path)
    {
        if (!obj.TryGetProperty(key, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        Error(Child(path, key), "Phải là chuỗi.");
        return null;
    }

    /// <summary>Đọc số thập phân (không qua <see cref="double"/>); null khi thiếu khóa hoặc sai kiểu.</summary>
    public decimal? Decimal(JsonElement obj, string key, string path)
    {
        if (!obj.TryGetProperty(key, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number))
        {
            return number;
        }

        Error(Child(path, key), "Phải là số.");
        return null;
    }

    /// <summary>Đọc số nguyên 32 bit; null khi thiếu khóa hoặc sai kiểu.</summary>
    public int? Int(JsonElement obj, string key, string path)
    {
        if (!obj.TryGetProperty(key, out var value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
        {
            return number;
        }

        Error(Child(path, key), "Phải là số nguyên.");
        return null;
    }

    /// <summary>Đọc mảng; mảng rỗng khi thiếu khóa (khóa tùy chọn), null khi sai kiểu.</summary>
    public IReadOnlyList<JsonElement>? Array(JsonElement obj, string key, string path)
    {
        if (!obj.TryGetProperty(key, out var value))
        {
            return [];
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            return value.EnumerateArray().ToArray();
        }

        Error(Child(path, key), "Phải là mảng.");
        return null;
    }
}
