using System.Text.Json;
using TADSS.Policy.Facts;

namespace TADSS.Policy.Parsing;

/// <summary>Đọc hằng vế phải của điều kiện so sánh và kiểm kiểu theo trường (V2).</summary>
internal sealed class ConditionValueReader
{
    private readonly PolicyJsonReader _reader;

    public ConditionValueReader(PolicyJsonReader reader)
    {
        _reader = reader;
    }

    /// <summary>Đọc mảng hằng (in / notIn / between); null khi có lỗi.</summary>
    public FieldValue[]? ReadList(JsonElement value, string path, (string Name, FieldType Type) field, int minCount, int? exactCount)
    {
        var count = value.ValueKind == JsonValueKind.Array ? value.GetArrayLength() : -1;
        if (count < minCount || (exactCount is { } exact && count != exact))
        {
            _reader.Error(path, exactCount is { } n ? $"Phải là mảng đúng {n} giá trị." : $"Phải là mảng có ít nhất {minCount} giá trị.");
            return null;
        }

        var items = value.EnumerateArray()
            .Select((item, index) => ReadConstant(item, PolicyJsonReader.Index(path, index), field))
            .ToList();
        return items.Any(item => item is null) ? null : items.Select(item => item.GetValueOrDefault()).ToArray();
    }

    /// <summary>Đọc một hằng cùng kiểu với trường, kiểm tập giá trị của trường enum; null khi có lỗi.</summary>
    public FieldValue? ReadConstant(JsonElement value, string path, (string Name, FieldType Type) field)
    {
        switch (field.Type)
        {
            case FieldType.Number when value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number):
                return FieldValue.Of(number);
            case FieldType.Bool when value.ValueKind is JsonValueKind.True or JsonValueKind.False:
                return FieldValue.Of(value.GetBoolean());
            case FieldType.Text when value.ValueKind == JsonValueKind.String:
                var text = value.GetString() ?? string.Empty;
                if (FieldCatalog.EnumValues.TryGetValue(field.Name, out var allowed) && !allowed.Contains(text))
                {
                    _reader.Error(path, $"Giá trị '{text}' không thuộc tập của '{field.Name}': {string.Join(", ", allowed.Order(StringComparer.Ordinal))}.");
                    return null;
                }

                return FieldValue.Of(text);
            default:
                _reader.Error(path, $"Giá trị phải cùng kiểu {field.Type} với trường '{field.Name}'.");
                return null;
        }
    }
}
