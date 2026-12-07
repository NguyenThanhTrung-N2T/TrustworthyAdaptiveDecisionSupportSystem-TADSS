using System.Text.Json;
using System.Text.RegularExpressions;
using TADSS.Policy.Facts;
using TADSS.Policy.Parsing;
using TADSS.Policy.Validation;

namespace TADSS.Policy.Sets;

/// <summary>Đọc <c>manifest.json</c> nghiêm ngặt. Lỗi mang tiền tố <c>manifest.json:</c> trong đường dẫn.</summary>
public static partial class ManifestParser
{
    /// <summary>Tên file manifest trong thư mục chính sách.</summary>
    public const string FileName = "manifest.json";

    /// <summary>Độ dài tối đa của <c>setVersion</c> (cột <c>policy_sets.set_version</c>).</summary>
    public const int MaxSetVersionLength = 64;

    private static readonly string[] TopKeys = ["schemaVersion", "setVersion", "currency", "reasonCodes", "metadataKeys", "routing", "policies"];
    private static readonly string[] TopRequired = ["schemaVersion", "setVersion", "currency", "routing", "policies"];
    private static readonly string[] EntryKeys = ["path", "sha256"];

    private static readonly Dictionary<string, FieldType> MetadataTypes = new(StringComparer.Ordinal)
    {
        ["number"] = FieldType.Number,
        ["text"] = FieldType.Text,
        ["bool"] = FieldType.Bool
    };

    /// <summary>Đọc manifest.</summary>
    /// <param name="utf8Json">Nội dung file.</param>
    /// <exception cref="PolicyValidationException">Khi manifest sai; mang mọi lỗi.</exception>
    public static PolicyManifest Parse(ReadOnlySpan<byte> utf8Json)
    {
        JsonDocument json;
        try
        {
            json = Utf8Json.Parse(utf8Json);
        }
        catch (JsonException exception)
        {
            throw new PolicyValidationException([new PolicyValidationError($"{FileName}:$", $"JSON không hợp lệ: {exception.Message}")]);
        }

        using (json)
        {
            var reader = new PolicyJsonReader();
            var manifest = Read(reader, json.RootElement);
            if (reader.Errors.Count > 0 || manifest is null)
            {
                var errors = reader.Errors.Count > 0 ? reader.Errors : [new PolicyValidationError("$", "Không dựng được manifest.")];
                throw new PolicyValidationException(errors.Select(e => e with { Path = $"{FileName}:{e.Path}" }).ToArray());
            }

            return manifest;
        }
    }

    private static PolicyManifest? Read(PolicyJsonReader reader, JsonElement root)
    {
        if (!reader.Object(root, "$", TopKeys, TopRequired))
        {
            return null;
        }

        var schemaVersion = reader.Int(root, "schemaVersion", "$");
        if (schemaVersion is { } version && version != 1)
        {
            reader.Error("$.schemaVersion", "Chỉ hỗ trợ schemaVersion 1.");
        }

        var setVersion = reader.String(root, "setVersion", "$");
        if (setVersion is not null && !SetVersionPattern().IsMatch(setVersion))
        {
            reader.Error("$.setVersion", $"setVersion dài 1…{MaxSetVersionLength} ký tự, chỉ gồm chữ, số, '.', '_', '-'.");
        }

        var currency = reader.String(root, "currency", "$");
        if (currency is not null && !CurrencyPattern().IsMatch(currency))
        {
            reader.Error("$.currency", "currency là mã ISO 4217 ba chữ hoa.");
        }

        var reasonCodes = ReasonCodes(reader, root);
        var metadataKeys = MetadataKeys(reader, root);
        var routing = root.TryGetProperty("routing", out var routingElement) ? Entry(reader, routingElement, "$.routing") : null;
        var policies = (reader.Array(root, "policies", "$") ?? [])
            .Select((item, index) => Entry(reader, item, PolicyJsonReader.Index("$.policies", index)))
            .ToList();
        if (root.TryGetProperty("policies", out var policiesElement) && policiesElement.ValueKind == JsonValueKind.Array && policies.Count == 0)
        {
            reader.Error("$.policies", "Cần ít nhất một file chính sách.");
        }

        return schemaVersion is { } schema && setVersion is not null && currency is not null && routing is not null
               && policies.All(entry => entry is not null)
            ? new PolicyManifest(schema, setVersion, currency, reasonCodes, metadataKeys, routing, policies.OfType<ManifestEntry>().ToArray())
            : null;
    }

    private static HashSet<string> ReasonCodes(PolicyJsonReader reader, JsonElement root)
    {
        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (item, index) in (reader.Array(root, "reasonCodes", "$") ?? []).Select((item, index) => (item, index)))
        {
            var path = PolicyJsonReader.Index("$.reasonCodes", index);
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } code || !ReasonCodePattern().IsMatch(code))
            {
                reader.Error(path, "Mã lý do phải là chuỗi khớp ^[A-Z][A-Z0-9_]{2,63}$.");
            }
            else if (!codes.Add(code))
            {
                reader.Error(path, $"Mã lý do '{code}' bị lặp.");
            }
        }

        return codes;
    }

    private static Dictionary<string, FieldType> MetadataKeys(PolicyJsonReader reader, JsonElement root)
    {
        var keys = new Dictionary<string, FieldType>(StringComparer.Ordinal);
        if (!root.TryGetProperty("metadataKeys", out var element))
        {
            return keys;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            reader.Error("$.metadataKeys", "Phải là object { \"khóa\": \"number|text|bool\" }.");
            return keys;
        }

        foreach (var property in element.EnumerateObject())
        {
            var path = PolicyJsonReader.Child("$.metadataKeys", property.Name);
            if (!MetadataKeyPattern().IsMatch(property.Name))
            {
                reader.Error(path, "Khóa metadata khớp ^[a-z][a-z0-9_]{0,63}$.");
            }
            else if (property.Value.ValueKind != JsonValueKind.String || !MetadataTypes.TryGetValue(property.Value.GetString() ?? string.Empty, out var type))
            {
                reader.Error(path, "Kiểu là number, text hoặc bool.");
            }
            else if (!keys.TryAdd(property.Name, type))
            {
                reader.Error(path, "Khóa bị lặp.");
            }
        }

        return keys;
    }

    private static ManifestEntry? Entry(PolicyJsonReader reader, JsonElement element, string path)
    {
        if (!reader.Object(element, path, EntryKeys, EntryKeys))
        {
            return null;
        }

        var file = reader.String(element, "path", path);
        var sha = reader.String(element, "sha256", path);
        if (file is not null && (!FileNamePattern().IsMatch(file) || file == FileName))
        {
            reader.Error($"{path}.path", "Tên file nằm ngay trong thư mục chính sách, khớp ^[a-z0-9][a-z0-9._-]{0,99}\\.json$, khác manifest.json.");
            file = null;
        }

        if (sha is not null && !ShaPattern().IsMatch(sha))
        {
            reader.Error($"{path}.sha256", "SHA-256 là 64 ký tự hex chữ thường.");
            sha = null;
        }

        return file is not null && sha is not null ? new ManifestEntry(file, sha) : null;
    }

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex SetVersionPattern();

    [GeneratedRegex("^[A-Z]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyPattern();

    [GeneratedRegex("^[A-Z][A-Z0-9_]{2,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ReasonCodePattern();

    [GeneratedRegex("^[a-z][a-z0-9_]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex MetadataKeyPattern();

    [GeneratedRegex(@"^[a-z0-9][a-z0-9._-]{0,99}\.json$", RegexOptions.CultureInvariant)]
    private static partial Regex FileNamePattern();

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.CultureInvariant)]
    private static partial Regex ShaPattern();
}
