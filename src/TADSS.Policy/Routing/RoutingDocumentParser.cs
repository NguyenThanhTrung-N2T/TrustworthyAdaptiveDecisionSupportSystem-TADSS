using System.Text.Json;
using TADSS.Policy.Conditions;
using TADSS.Policy.Parsing;
using TADSS.Policy.Validation;

namespace TADSS.Policy.Routing;

/// <summary>
/// Đọc <c>routing.json</c> nghiêm ngặt (khóa lạ, kiểu, điều kiện như file chính sách). Kiểm liên kết tới strategy, đoạn ô của nhánh và
/// bí mật do <see cref="Sets.PolicySetBuilder"/> làm vì cần biết cả bộ.
/// </summary>
public static class RoutingDocumentParser
{
    private static readonly string[] TopKeys = ["schemaVersion", "default", "rules", "experiment"];
    private static readonly string[] TopRequired = ["schemaVersion", "default"];
    private static readonly string[] RuleKeys = ["name", "when", "strategy"];
    private static readonly string[] ExperimentKeys = ["id", "salt", "hashVersion", "unit", "when", "arms"];
    private static readonly string[] ExperimentRequired = ["id", "salt", "hashVersion", "unit", "arms"];
    private static readonly string[] ArmKeys = ["name", "strategy", "rangeStart", "rangeEnd", "active"];

    /// <summary>Đọc một file định tuyến.</summary>
    /// <param name="utf8Json">Nội dung file (UTF-8).</param>
    /// <param name="context">Khóa metadata (điều kiện được dùng <c>metadata.&lt;khóa&gt;</c> đã khai báo).</param>
    /// <exception cref="PolicyValidationException">Khi file sai; mang mọi lỗi.</exception>
    public static RoutingDocument Parse(ReadOnlySpan<byte> utf8Json, PolicyParseContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        JsonDocument json;
        try
        {
            json = Utf8Json.Parse(utf8Json);
        }
        catch (JsonException exception)
        {
            throw new PolicyValidationException([new PolicyValidationError("$", $"JSON không hợp lệ: {exception.Message}")]);
        }

        using (json)
        {
            var reader = new PolicyJsonReader();
            var conditions = new ConditionJsonReader(reader, context);
            var root = json.RootElement;
            if (!reader.Object(root, "$", TopKeys, TopRequired))
            {
                throw new PolicyValidationException(reader.Errors);
            }

            var schemaVersion = reader.Int(root, "schemaVersion", "$");
            if (schemaVersion is { } version && version != 1)
            {
                reader.Error("$.schemaVersion", "Chỉ hỗ trợ schemaVersion 1.");
            }

            var defaultStrategy = reader.String(root, "default", "$");
            var rules = (reader.Array(root, "rules", "$") ?? [])
                .Select((item, index) => Rule(reader, conditions, item, PolicyJsonReader.Index("$.rules", index)))
                .ToList();
            var experiment = root.TryGetProperty("experiment", out var experimentElement)
                ? ReadExperiment(reader, conditions, experimentElement)
                : null;

            if (reader.Errors.Count == 0 && schemaVersion is { } schema && defaultStrategy is not null
                && rules.All(rule => rule is not null) && (experiment is not null || !root.TryGetProperty("experiment", out _)))
            {
                return new RoutingDocument(schema, defaultStrategy, rules.OfType<RoutingRule>().ToArray(), experiment);
            }

            if (reader.Errors.Count == 0)
            {
                reader.Error("$", "Không dựng được bộ định tuyến từ file.");
            }

            throw new PolicyValidationException(reader.Errors);
        }
    }

    private static RoutingRule? Rule(PolicyJsonReader reader, ConditionJsonReader conditions, JsonElement item, string path)
    {
        if (!reader.Object(item, path, RuleKeys, RuleKeys))
        {
            return null;
        }

        var when = item.TryGetProperty("when", out var whenElement) ? conditions.Read(whenElement, PolicyJsonReader.Child(path, "when")) : null;
        var name = reader.String(item, "name", path);
        var strategy = reader.String(item, "strategy", path);
        return name is not null && when is not null && strategy is not null ? new RoutingRule(name, when, strategy) : null;
    }

    private static Experiment? ReadExperiment(PolicyJsonReader reader, ConditionJsonReader conditions, JsonElement element)
    {
        const string path = "$.experiment";
        if (!reader.Object(element, path, ExperimentKeys, ExperimentRequired))
        {
            return null;
        }

        var id = reader.String(element, "id", path);
        var salt = reader.String(element, "salt", path);
        var hashVersion = reader.String(element, "hashVersion", path);
        if (hashVersion is not null && hashVersion != ExperimentBucketer.HashVersion)
        {
            reader.Error($"{path}.hashVersion", $"Chỉ hỗ trợ {ExperimentBucketer.HashVersion}.");
        }

        var unitText = reader.String(element, "unit", path);
        ExperimentUnit? unit = unitText switch
        {
            "customer" => ExperimentUnit.Customer,
            "reservation" => ExperimentUnit.Reservation,
            null => null,
            _ => null
        };
        if (unitText is not null && unit is null)
        {
            reader.Error($"{path}.unit", "unit là customer hoặc reservation.");
        }

        var hasWhen = element.TryGetProperty("when", out var whenElement);
        var when = hasWhen ? conditions.Read(whenElement, $"{path}.when") : null;
        var armElements = reader.Array(element, "arms", path) ?? [];
        if (element.TryGetProperty("arms", out var armsProperty) && armsProperty.ValueKind == JsonValueKind.Array && armElements.Count == 0)
        {
            reader.Error($"{path}.arms", "Cần ít nhất một nhánh.");
        }

        var arms = armElements.Select((item, index) => Arm(reader, item, PolicyJsonReader.Index($"{path}.arms", index))).ToList();
        if (id is null || salt is null || hashVersion is null || unit is not { } experimentUnit || (hasWhen && when is null)
            || arms.Count == 0 || arms.Any(arm => arm is null))
        {
            return null;
        }

        return new Experiment(id, salt, hashVersion, experimentUnit, when, arms.OfType<ExperimentArm>().ToArray());
    }

    private static ExperimentArm? Arm(PolicyJsonReader reader, JsonElement item, string path)
    {
        if (!reader.Object(item, path, ArmKeys, ArmKeys))
        {
            return null;
        }

        var name = reader.String(item, "name", path);
        var strategy = reader.String(item, "strategy", path);
        var start = reader.Int(item, "rangeStart", path);
        var end = reader.Int(item, "rangeEnd", path);
        var active = reader.Int(item, "active", path);
        return name is not null && strategy is not null && start is { } s && end is { } e && active is { } a
            ? new ExperimentArm(name, strategy, s, e, a)
            : null;
    }
}
