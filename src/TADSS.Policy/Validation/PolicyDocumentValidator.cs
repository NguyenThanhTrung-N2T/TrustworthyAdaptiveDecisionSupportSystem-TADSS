using System.Text.RegularExpressions;
using TADSS.Policy.Documents;
using TADSS.Policy.Facts;
using TADSS.Policy.Parsing;

namespace TADSS.Policy.Validation;

/// <summary>
/// Kiểm ngữ nghĩa của một chính sách đã đọc (V1, V5–V8, V10 của plan 6D-A): định danh, thứ tự luật cơ sở, miền giá trị tỷ lệ và
/// tham số điều chỉnh, mã lý do, tên luật duy nhất, lý do và chỗ giữ <c>{trường}</c>. Gom mọi lỗi.
/// </summary>
public static partial class PolicyDocumentValidator
{
    /// <summary>Phiên bản schema đợt A hỗ trợ.</summary>
    public const int SupportedSchemaVersion = 1;

    /// <summary>Độ dài tối đa của <c>version</c> (cột <c>strategy_version</c> giới hạn 20).</summary>
    public const int MaxVersionLength = 20;

    /// <summary>Độ dài tối đa của lý do và mô tả khuyến nghị.</summary>
    public const int MaxReasonLength = 500;

    /// <summary>Độ dài tối đa của tên luật.</summary>
    public const int MaxRuleNameLength = 64;

    /// <summary>Trả mọi lỗi ngữ nghĩa (rỗng khi hợp lệ).</summary>
    /// <param name="document">Chính sách đã đọc.</param>
    /// <param name="context">Khóa metadata và mã lý do được dùng.</param>
    public static IReadOnlyList<PolicyValidationError> Validate(PolicyDocument document, PolicyParseContext context)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(context);

        var errors = new List<PolicyValidationError>();
        void Error(string path, string message) => errors.Add(new PolicyValidationError(path, message));

        // V1: định danh của file.
        if (document.SchemaVersion != SupportedSchemaVersion)
        {
            Error("$.schemaVersion", $"Chỉ hỗ trợ schemaVersion {SupportedSchemaVersion}.");
        }

        if (!PolicyNamePattern().IsMatch(document.Name))
        {
            Error("$.name", "Tên phải khớp ^[a-z0-9][a-z0-9-]{2,63}$.");
        }

        if (string.IsNullOrWhiteSpace(document.Version) || document.Version.Length > MaxVersionLength)
        {
            Error("$.version", $"version dài 1…{MaxVersionLength} ký tự.");
        }

        if (!CurrencyPattern().IsMatch(document.Currency))
        {
            Error("$.currency", "currency là mã ISO 4217 ba chữ hoa.");
        }

        // V5: luật khớp đầu tiên thắng, chỉ luật cuối không có điều kiện.
        if (document.Base.Count == 0)
        {
            Error("$.base", "Cần ít nhất một luật cơ sở.");
        }
        else if (document.Base[^1].When is not null)
        {
            Error("$.base", "Luật cơ sở cuối cùng phải không có when (bắt mọi trường hợp còn lại).");
        }

        for (var i = 0; i < document.Base.Count; i++)
        {
            if (i < document.Base.Count - 1 && document.Base[i].When is null)
            {
                Error($"$.base[{i}]", "Chỉ luật cơ sở cuối cùng được bỏ when; luật sau nó không bao giờ được dùng.");
            }

            CheckRate(errors, $"$.base[{i}].rate", document.Base[i].Rate);
        }

        // V6, V7: miền giá trị của điều chỉnh và giới hạn.
        for (var i = 0; i < document.Adjustments.Count; i++)
        {
            CheckAdjustmentValue(errors, $"$.adjustments[{i}].value", document.Adjustments[i]);
        }

        CheckBounds(errors, document.Bounds);

        // V8, V10: mã lý do, tên, lý do và chỗ giữ của mọi luật.
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in Rules(document))
        {
            if (string.IsNullOrWhiteSpace(rule.Name) || rule.Name.Length > MaxRuleNameLength)
            {
                Error($"{rule.Path}.name", $"Tên luật dài 1…{MaxRuleNameLength} ký tự.");
            }
            else if (!names.Add(rule.Name))
            {
                Error($"{rule.Path}.name", $"Tên luật '{rule.Name}' bị trùng trong file.");
            }

            if (!ReasonCodePattern().IsMatch(rule.ReasonCode))
            {
                Error($"{rule.Path}.reasonCode", "Mã lý do phải khớp ^[A-Z][A-Z0-9_]{2,63}$.");
            }
            else if (!context.AllowedReasonCodes.Contains(rule.ReasonCode))
            {
                Error($"{rule.Path}.reasonCode", $"Mã lý do '{rule.ReasonCode}' không có trong tập được dùng (khai báo thêm trong manifest).");
            }

            CheckText(errors, $"{rule.Path}.reason", rule.Reason, context);
        }

        for (var i = 0; i < document.ApprovalGates.Count; i++)
        {
            var recommendations = document.ApprovalGates[i].Recommendations;
            for (var j = 0; j < recommendations.Count; j++)
            {
                CheckText(errors, $"$.approvalGates[{i}].recommendations[{j}].text", recommendations[j].Text, context);
            }
        }

        return errors;
    }

    /// <summary>Ném <see cref="PolicyValidationException"/> khi có lỗi.</summary>
    /// <param name="document">Chính sách đã đọc.</param>
    /// <param name="context">Khóa metadata và mã lý do được dùng.</param>
    public static void ThrowIfInvalid(PolicyDocument document, PolicyParseContext context)
    {
        var errors = Validate(document, context);
        if (errors.Count > 0)
        {
            throw new PolicyValidationException(errors);
        }
    }

    private static IEnumerable<(string Path, string Name, string ReasonCode, string Reason)> Rules(PolicyDocument document) =>
        document.RejectGates.Select((g, i) => ($"$.rejectGates[{i}]", g.Name, g.ReasonCode, g.Reason))
            .Concat(document.ApprovalGates.Select((g, i) => ($"$.approvalGates[{i}]", g.Name, g.ReasonCode, g.Reason)))
            .Concat(document.Base.Select((r, i) => ($"$.base[{i}]", r.Name, r.ReasonCode, r.Reason)))
            .Concat(document.Adjustments.Select((a, i) => ($"$.adjustments[{i}]", a.Name, a.ReasonCode, a.Reason)));

    private static void CheckRate(List<PolicyValidationError> errors, string path, decimal rate)
    {
        if (rate is < 0m or > 1m || !HasAtMostFourDecimals(rate))
        {
            errors.Add(new PolicyValidationError(path, "Tỷ lệ phải trong [0, 1] và tối đa 4 chữ số thập phân."));
        }
    }

    private static void CheckAdjustmentValue(List<PolicyValidationError> errors, string path, Adjustment adjustment)
    {
        var (min, max) = adjustment.Op switch
        {
            AdjustmentOperation.Add => (-1m, 1m),
            AdjustmentOperation.Multiply => (0m, 10m),
            _ => (0m, 1m)
        };

        if (adjustment.Value < min || adjustment.Value > max || !HasAtMostFourDecimals(adjustment.Value))
        {
            errors.Add(new PolicyValidationError(path, $"Giá trị của phép {adjustment.Op} phải trong [{min}, {max}] và tối đa 4 chữ số thập phân."));
        }
    }

    private static void CheckBounds(List<PolicyValidationError> errors, DepositBounds bounds)
    {
        CheckRate(errors, "$.bounds.floor", bounds.Floor);
        CheckRate(errors, "$.bounds.ceiling", bounds.Ceiling);
        if (bounds.Floor > bounds.Ceiling)
        {
            errors.Add(new PolicyValidationError("$.bounds", "floor phải nhỏ hơn hoặc bằng ceiling."));
        }

        if (bounds.Step is { } step && (step <= 0m || step > 1m || !HasAtMostFourDecimals(step)))
        {
            errors.Add(new PolicyValidationError("$.bounds.step", "step phải trong (0, 1] và tối đa 4 chữ số thập phân."));
        }
    }

    private static void CheckText(List<PolicyValidationError> errors, string path, string text, PolicyParseContext context)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxReasonLength)
        {
            errors.Add(new PolicyValidationError(path, $"Nội dung dài 1…{MaxReasonLength} ký tự."));
            return;
        }

        // Giá trị của chỗ giữ có thể rỗng (metadata chuỗi rỗng) ⇒ mô tả khuyến nghị rỗng làm SDK ném lỗi và đơn rơi về cọc 100 %.
        if (string.IsNullOrWhiteSpace(PlaceholderPattern().Replace(text, string.Empty)))
        {
            errors.Add(new PolicyValidationError(path, "Nội dung phải có chữ ngoài các chỗ giữ {trường}."));
        }

        foreach (var field in PlaceholderPattern().Matches(text).Select(match => match.Groups["field"].Value)
                     .Where(field => !FieldCatalog.TryGet(field, context.MetadataKeys, out _)))
        {
            errors.Add(new PolicyValidationError(path, $"Chỗ giữ '{{{field}}}' không phải trường trong danh mục."));
        }
    }

    private static bool HasAtMostFourDecimals(decimal value) => decimal.Round(value, 4) == value;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{2,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex PolicyNamePattern();

    [GeneratedRegex("^[A-Z]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyPattern();

    [GeneratedRegex("^[A-Z][A-Z0-9_]{2,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ReasonCodePattern();

    [GeneratedRegex(@"\{(?<field>[^{}]*)\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderPattern();
}
