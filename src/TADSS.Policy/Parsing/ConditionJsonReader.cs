using System.Text.Json;
using TADSS.Policy.Conditions;
using TADSS.Policy.Facts;

namespace TADSS.Policy.Parsing;

/// <summary>
/// Đọc cây điều kiện (<c>{ "all": [...] }</c>, <c>{ "any": [...] }</c>, <c>{ "not": {...} }</c>,
/// <c>{ "field", "op", "value" | "ref" }</c>) và kiểm kiểu theo danh mục trường (V2), độ sâu (V3), phần đợt B (V4).
/// </summary>
internal sealed class ConditionJsonReader
{
    /// <summary>Số tầng <c>all/any/not</c> lồng nhau tối đa.</summary>
    public const int MaxDepth = 4;

    private static readonly string[] CompareKeys = ["field", "op", "value", "ref"];
    private static readonly string[] CompareRequiredKeys = ["field", "op"];

    private readonly PolicyJsonReader _reader;
    private readonly PolicyParseContext _context;
    private readonly ConditionValueReader _values;

    public ConditionJsonReader(PolicyJsonReader reader, PolicyParseContext context)
    {
        _reader = reader;
        _context = context;
        _values = new ConditionValueReader(reader);
    }

    /// <summary>Đọc một điều kiện; null khi có lỗi (đã ghi vào bộ đọc).</summary>
    public Condition? Read(JsonElement element, string path, int depth = 0)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            _reader.Error(path, "Điều kiện phải là object.");
            return null;
        }

        var forms = element.EnumerateObject().Select(p => p.Name)
            .Where(name => name is "all" or "any" or "not" or "field").Distinct().ToList();
        if (forms.Count != 1)
        {
            _reader.Error(path, forms.Count == 0
                ? "Điều kiện phải có đúng một dạng: all, any, not hoặc field."
                : $"Điều kiện chỉ được có một dạng, đang có: {string.Join(", ", forms)}.");
            return null;
        }

        var form = forms[0];
        if (form == "field")
        {
            return ReadCompare(element, path);
        }

        _reader.Object(element, path, [form], [form]);
        if (depth >= MaxDepth)
        {
            _reader.Error(path, $"Lồng all/any/not quá {MaxDepth} tầng.");
            return null;
        }

        var childPath = PolicyJsonReader.Child(path, form);
        var child = element.GetProperty(form);
        if (form == "not")
        {
            var inner = Read(child, childPath, depth + 1);
            return inner is null ? null : new NotCondition(inner);
        }

        if (child.ValueKind != JsonValueKind.Array || child.GetArrayLength() == 0)
        {
            _reader.Error(childPath, "Phải là mảng có ít nhất một điều kiện.");
            return null;
        }

        var items = child.EnumerateArray()
            .Select((item, index) => Read(item, PolicyJsonReader.Index(childPath, index), depth + 1))
            .ToList();
        if (items.Any(item => item is null))
        {
            return null;
        }

        var conditions = items.OfType<Condition>().ToArray();
        return form == "all" ? new AllCondition(conditions) : new AnyCondition(conditions);
    }

    private CompareCondition? ReadCompare(JsonElement element, string path)
    {
        _reader.Object(element, path, CompareKeys, CompareRequiredKeys);
        var field = ReadField(element, "field", path);
        var opText = _reader.String(element, "op", path);
        var op = default(CompareOperator);
        var opValid = opText is not null && CompareOperatorText.TryParse(opText, out op);
        if (opText is not null && !opValid)
        {
            _reader.Error(PolicyJsonReader.Child(path, "op"),
                $"Toán tử '{opText}' không hỗ trợ; dùng == != < <= > >= in notIn between exists.");
        }

        if (field is not { } left || !opValid)
        {
            return null;
        }

        var hasValue = element.TryGetProperty("value", out var value);
        var hasRef = element.TryGetProperty("ref", out _);
        if (op == CompareOperator.Exists)
        {
            if (hasValue || hasRef)
            {
                _reader.Error(path, "Toán tử exists không kèm value hay ref.");
                return null;
            }

            return new CompareCondition(left.Name, op, [], null);
        }

        if (CompareOperatorText.IsNumericOnly(op) && left.Type != FieldType.Number)
        {
            _reader.Error(PolicyJsonReader.Child(path, "op"), $"Toán tử '{opText}' chỉ dùng cho trường số; '{left.Name}' là {left.Type}.");
            return null;
        }

        if (hasRef)
        {
            return ReadRef(element, path, left, op, hasValue);
        }

        var valuePath = PolicyJsonReader.Child(path, "value");
        if (!hasValue)
        {
            _reader.Error(valuePath, "Thiếu value (hoặc ref).");
            return null;
        }

        var values = op switch
        {
            CompareOperator.In or CompareOperator.NotIn => _values.ReadList(value, valuePath, left, minCount: 1, exactCount: null),
            CompareOperator.Between => _values.ReadList(value, valuePath, left, minCount: 2, exactCount: 2),
            _ => _values.ReadConstant(value, valuePath, left) is { } single ? [single] : null
        };
        if (values is null)
        {
            return null;
        }

        if (op == CompareOperator.Between && values[0].Number > values[1].Number)
        {
            _reader.Error(valuePath, "between cần hai giá trị tăng dần [a, b].");
            return null;
        }

        return new CompareCondition(left.Name, op, values, null);
    }

    private CompareCondition? ReadRef(JsonElement element, string path, (string Name, FieldType Type) left, CompareOperator op, bool hasValue)
    {
        if (hasValue)
        {
            _reader.Error(path, "Không dùng cùng lúc value và ref.");
            return null;
        }

        if (!CompareOperatorText.SupportsRef(op))
        {
            _reader.Error(PolicyJsonReader.Child(path, "op"), "ref chỉ dùng với == != < <= > >=.");
            return null;
        }

        if (ReadField(element, "ref", path) is not { } right)
        {
            return null;
        }

        if (right.Type != left.Type)
        {
            _reader.Error(PolicyJsonReader.Child(path, "ref"), $"Trường '{right.Name}' ({right.Type}) khác kiểu với '{left.Name}' ({left.Type}).");
            return null;
        }

        return new CompareCondition(left.Name, op, [], right.Name);
    }

    private (string Name, FieldType Type)? ReadField(JsonElement element, string key, string path)
    {
        var name = _reader.String(element, key, path);
        if (name is null)
        {
            return null;
        }

        var fieldPath = PolicyJsonReader.Child(path, key);
        if (name == "risk" || name.StartsWith("risk.", StringComparison.Ordinal))
        {
            _reader.Error(fieldPath, PolicyJsonReader.StageBMessage);
            return null;
        }

        if (!FieldCatalog.TryGet(name, _context.MetadataKeys, out var type))
        {
            _reader.Error(fieldPath, $"Trường '{name}' không có trong danh mục (metadata phải khai báo trong manifest).");
            return null;
        }

        return (name, type);
    }
}
