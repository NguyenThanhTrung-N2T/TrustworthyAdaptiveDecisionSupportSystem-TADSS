using System.Text.Json;
using TADSS.Policy.Documents;
using TADSS.Policy.Validation;

namespace TADSS.Policy.Parsing;

/// <summary>
/// Đọc file chính sách schema v1 từ JSON UTF-8 một cách nghiêm ngặt rồi kiểm ngữ nghĩa. Hai tầng, mỗi tầng gom đủ lỗi rồi mới ném:
/// tầng đọc (JSON hợp lệ, không chú thích / dấu phẩy thừa, khóa lạ ở mọi cấp, khóa lặp, thiếu khóa, sai kiểu, điều kiện V2–V4,
/// khuyến nghị V9) và tầng kiểm trên record (<see cref="PolicyDocumentValidator"/>: V1, V5–V8, V10), chỉ chạy khi tầng đọc sạch.
/// </summary>
public static class PolicyDocumentParser
{
    private static readonly string[] TopLevelKeys =
        ["schemaVersion", "name", "version", "currency", "rejectGates", "approvalGates", "base", "adjustments", "bounds"];

    private static readonly string[] RequiredKeys = ["schemaVersion", "name", "version", "currency", "base", "bounds"];

    /// <summary>Đọc và kiểm một file chính sách.</summary>
    /// <param name="utf8Json">Nội dung file (UTF-8).</param>
    /// <param name="context">Khóa metadata và mã lý do được dùng.</param>
    /// <exception cref="PolicyValidationException">Khi file sai; mang mọi lỗi của tầng đang kiểm.</exception>
    public static PolicyDocument Parse(ReadOnlySpan<byte> utf8Json, PolicyParseContext context)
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
            var document = Read(json.RootElement, context);
            PolicyDocumentValidator.ThrowIfInvalid(document, context);
            return document;
        }
    }

    private static PolicyDocument Read(JsonElement root, PolicyParseContext context)
    {
        var reader = new PolicyJsonReader();
        if (!reader.Object(root, "$", TopLevelKeys, RequiredKeys))
        {
            throw new PolicyValidationException(reader.Errors);
        }

        var schemaVersion = reader.Int(root, "schemaVersion", "$");
        var name = reader.String(root, "name", "$");
        var version = reader.String(root, "version", "$");
        var currency = reader.String(root, "currency", "$");

        var rules = new PolicyRuleJsonReader(reader, new ConditionJsonReader(reader, context));
        var rejectGates = rules.Gates(root, "rejectGates", approval: false);
        var approvalGates = rules.Gates(root, "approvalGates", approval: true);
        var baseRules = rules.Base(root);
        var adjustments = rules.Adjustments(root);
        var bounds = rules.Bounds(root);

        if (reader.Errors.Count == 0
            && schemaVersion is { } schema && name is not null && version is not null && currency is not null && bounds is not null)
        {
            return new PolicyDocument(schema, name, version, currency, rejectGates, approvalGates, baseRules, adjustments, bounds);
        }

        if (reader.Errors.Count == 0)
        {
            reader.Error("$", "Không dựng được chính sách từ file.");
        }

        throw new PolicyValidationException(reader.Errors);
    }
}
