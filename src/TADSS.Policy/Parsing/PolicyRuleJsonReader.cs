using System.Text.Json;
using Shared.DecisionContractSDK.Enums;
using TADSS.Policy.Documents;

namespace TADSS.Policy.Parsing;

/// <summary>Đọc các nhóm luật của file chính sách: cổng từ chối / duyệt, luật cơ sở, điều chỉnh, giới hạn.</summary>
internal sealed class PolicyRuleJsonReader
{
    private static readonly string[] GateKeys = ["name", "when", "reasonCode", "reason", "recommendations"];
    private static readonly string[] GateRequiredKeys = ["name", "when", "reasonCode", "reason"];
    private static readonly string[] RecommendationKeys = ["type", "text"];
    private static readonly string[] BaseKeys = ["name", "when", "rate", "reasonCode", "reason"];
    private static readonly string[] BaseRequiredKeys = ["name", "rate", "reasonCode", "reason"];
    private static readonly string[] AdjustmentKeys = ["name", "when", "op", "value", "reasonCode", "reason"];
    private static readonly string[] BoundsKeys = ["floor", "ceiling", "step"];
    private static readonly string[] BoundsRequiredKeys = ["floor", "ceiling"];

    private static readonly Dictionary<string, AdjustmentOperation> Operations = new(StringComparer.Ordinal)
    {
        ["add"] = AdjustmentOperation.Add,
        ["multiply"] = AdjustmentOperation.Multiply,
        ["capAt"] = AdjustmentOperation.CapAt,
        ["floorAt"] = AdjustmentOperation.FloorAt
    };

    private readonly PolicyJsonReader _reader;
    private readonly ConditionJsonReader _conditions;

    public PolicyRuleJsonReader(PolicyJsonReader reader, ConditionJsonReader conditions)
    {
        _reader = reader;
        _conditions = conditions;
    }

    /// <summary>Đọc một mảng cổng; chỉ cổng duyệt được có <c>recommendations</c> (V9).</summary>
    public IReadOnlyList<GateRule> Gates(JsonElement root, string key, bool approval)
    {
        var path = PolicyJsonReader.Child("$", key);
        var gates = new List<GateRule>();
        foreach (var (item, index) in (_reader.Array(root, key, "$") ?? []).Select((item, index) => (item, index)))
        {
            var itemPath = PolicyJsonReader.Index(path, index);
            if (!_reader.Object(item, itemPath, GateKeys, GateRequiredKeys))
            {
                continue;
            }

            var recommendations = Recommendations(item, itemPath, approval);
            var when = item.TryGetProperty("when", out var whenElement)
                ? _conditions.Read(whenElement, PolicyJsonReader.Child(itemPath, "when"))
                : null;
            var name = _reader.String(item, "name", itemPath);
            var reasonCode = _reader.String(item, "reasonCode", itemPath);
            var reason = _reader.String(item, "reason", itemPath);
            if (name is not null && when is not null && reasonCode is not null && reason is not null && recommendations is not null)
            {
                gates.Add(new GateRule(name, when, reasonCode, reason, recommendations));
            }
        }

        return gates;
    }

    /// <summary>Đọc luật mức cọc cơ sở (thứ tự và luật cuối không điều kiện do bộ kiểm xét, V5).</summary>
    public IReadOnlyList<BaseRule> Base(JsonElement root)
    {
        var rules = new List<BaseRule>();
        foreach (var (item, index) in (_reader.Array(root, "base", "$") ?? []).Select((item, index) => (item, index)))
        {
            var itemPath = PolicyJsonReader.Index("$.base", index);
            if (!_reader.Object(item, itemPath, BaseKeys, BaseRequiredKeys))
            {
                continue;
            }

            var hasWhen = item.TryGetProperty("when", out var whenElement);
            var when = hasWhen ? _conditions.Read(whenElement, PolicyJsonReader.Child(itemPath, "when")) : null;
            var name = _reader.String(item, "name", itemPath);
            var rate = _reader.Decimal(item, "rate", itemPath);
            var reasonCode = _reader.String(item, "reasonCode", itemPath);
            var reason = _reader.String(item, "reason", itemPath);
            if (name is not null && rate is { } value && reasonCode is not null && reason is not null && (!hasWhen || when is not null))
            {
                rules.Add(new BaseRule(name, when, value, reasonCode, reason));
            }
        }

        return rules;
    }

    /// <summary>Đọc các điều chỉnh mức cọc.</summary>
    public IReadOnlyList<Adjustment> Adjustments(JsonElement root)
    {
        var adjustments = new List<Adjustment>();
        foreach (var (item, index) in (_reader.Array(root, "adjustments", "$") ?? []).Select((item, index) => (item, index)))
        {
            var itemPath = PolicyJsonReader.Index("$.adjustments", index);
            if (!_reader.Object(item, itemPath, AdjustmentKeys, AdjustmentKeys))
            {
                continue;
            }

            var when = item.TryGetProperty("when", out var whenElement)
                ? _conditions.Read(whenElement, PolicyJsonReader.Child(itemPath, "when"))
                : null;
            var opText = _reader.String(item, "op", itemPath);
            AdjustmentOperation? op = null;
            if (opText is not null)
            {
                if (Operations.TryGetValue(opText, out var parsed))
                {
                    op = parsed;
                }
                else
                {
                    _reader.Error(PolicyJsonReader.Child(itemPath, "op"), $"Phép điều chỉnh '{opText}' không hỗ trợ; dùng add, multiply, capAt, floorAt.");
                }
            }

            var name = _reader.String(item, "name", itemPath);
            var value = _reader.Decimal(item, "value", itemPath);
            var reasonCode = _reader.String(item, "reasonCode", itemPath);
            var reason = _reader.String(item, "reason", itemPath);
            if (name is not null && when is not null && op is { } operation && value is { } number && reasonCode is not null && reason is not null)
            {
                adjustments.Add(new Adjustment(name, when, operation, number, reasonCode, reason));
            }
        }

        return adjustments;
    }

    /// <summary>Đọc giới hạn của tỷ lệ cọc.</summary>
    public DepositBounds? Bounds(JsonElement root)
    {
        if (!root.TryGetProperty("bounds", out var bounds) || !_reader.Object(bounds, "$.bounds", BoundsKeys, BoundsRequiredKeys))
        {
            return null;
        }

        var floor = _reader.Decimal(bounds, "floor", "$.bounds");
        var ceiling = _reader.Decimal(bounds, "ceiling", "$.bounds");
        var step = _reader.Decimal(bounds, "step", "$.bounds");
        var stepInvalid = bounds.TryGetProperty("step", out _) && step is null;
        return floor is { } f && ceiling is { } c && !stepInvalid ? new DepositBounds(f, c, step) : null;
    }

    private IReadOnlyList<RecommendationSpec>? Recommendations(JsonElement gate, string gatePath, bool approval)
    {
        if (!gate.TryGetProperty("recommendations", out _))
        {
            return [];
        }

        var path = PolicyJsonReader.Child(gatePath, "recommendations");
        if (!approval)
        {
            _reader.Error(path, "Chỉ cổng duyệt (approvalGates) có khuyến nghị.");
            return null;
        }

        var items = _reader.Array(gate, "recommendations", gatePath);
        if (items is null)
        {
            return null;
        }

        var specs = new List<RecommendationSpec>();
        var valid = true;
        foreach (var (item, index) in items.Select((item, index) => (item, index)))
        {
            var itemPath = PolicyJsonReader.Index(path, index);
            if (!_reader.Object(item, itemPath, RecommendationKeys, RecommendationKeys))
            {
                valid = false;
                continue;
            }

            var typeText = _reader.String(item, "type", itemPath);
            var text = _reader.String(item, "text", itemPath);
            var typeValid = typeText is not null && Enum.GetNames<RecommendationType>().Contains(typeText, StringComparer.Ordinal);
            if (typeText is not null && !typeValid)
            {
                _reader.Error(PolicyJsonReader.Child(itemPath, "type"),
                    $"Loại khuyến nghị '{typeText}' không có; dùng {string.Join(", ", Enum.GetNames<RecommendationType>())}.");
            }

            if (typeValid && typeText is not null && text is not null)
            {
                specs.Add(new RecommendationSpec(Enum.Parse<RecommendationType>(typeText), text));
            }
            else
            {
                valid = false;
            }
        }

        return valid ? specs : null;
    }
}
