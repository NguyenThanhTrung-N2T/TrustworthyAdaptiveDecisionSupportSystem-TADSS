using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TADSS.Policy.Documents;
using TADSS.Policy.Parsing;
using TADSS.Policy.Routing;
using TADSS.Policy.Validation;

namespace TADSS.Policy.Sets;

/// <summary>
/// Dựng một <see cref="PolicySet"/> từ nội dung thô qua bốn bước (K7): (1) schema và băm của từng file, (2) ngữ nghĩa giữa các file
/// (tiền tệ chung, tên duy nhất), (3) liên kết của định tuyến (<see cref="PolicySetLinkValidator"/>), (4) dựng băm và nội dung lưu trữ.
/// Mọi lỗi được gom, đường dẫn mang tiền tố tên file (ví dụ <c>smashcourt-default.json:$.currency</c>). Hàm thuần.
/// </summary>
public static class PolicySetBuilder
{
    /// <summary>Dựng bộ chính sách.</summary>
    /// <param name="source">Manifest và các file.</param>
    /// <param name="externalStrategyNames">Tên strategy C# đã đăng ký (định tuyến được trỏ tới; file chính sách không được trùng tên).</param>
    /// <param name="experimentSecretConfigured">Đã cấu hình bí mật chia nhánh (bắt buộc khi có thí nghiệm).</param>
    /// <exception cref="PolicyValidationException">Khi bộ sai; mang mọi lỗi tìm được.</exception>
    public static PolicySet Build(PolicySource source, IReadOnlySet<string> externalStrategyNames, bool experimentSecretConfigured)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(externalStrategyNames);

        var manifest = ManifestParser.Parse(source.ManifestBytes);
        var context = new PolicyParseContext(manifest.MetadataKeys, PolicyReasonCodes.BuiltIn.Concat(manifest.ReasonCodes).ToHashSet(StringComparer.Ordinal));
        var errors = new List<PolicyValidationError>();

        // Bước 1: mọi file có mặt, băm khớp, đọc được.
        var duplicatePaths = manifest.Policies.Select(entry => entry.Path).Append(manifest.Routing.Path)
            .GroupBy(path => path, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key);
        errors.AddRange(duplicatePaths.Select(path => new PolicyValidationError($"{ManifestParser.FileName}:$", $"File '{path}' khai báo hơn một lần.")));

        var routingBytes = VerifiedBytes(source, manifest.Routing, $"{ManifestParser.FileName}:$.routing", errors);
        var routing = routingBytes is null ? null : ParseFile(manifest.Routing.Path, errors, () => RoutingDocumentParser.Parse(routingBytes, context));

        var policies = new List<PolicyDocument>();
        var namesOfInvalidFiles = new List<string>();
        for (var i = 0; i < manifest.Policies.Count; i++)
        {
            var entry = manifest.Policies[i];
            var bytes = VerifiedBytes(source, entry, $"{ManifestParser.FileName}:$.policies[{i}]", errors);
            var document = bytes is null ? null : ParseFile(entry.Path, errors, () => PolicyDocumentParser.Parse(bytes, context));
            if (document is null && bytes is not null && LenientName(bytes) is { } name)
            {
                // File hỏng vẫn có tên: tính vào tập strategy để định tuyến không báo thêm lỗi "không có strategy" gây hiểu lầm.
                namesOfInvalidFiles.Add(name);
            }

            if (document is not null)
            {
                policies.Add(document);

                // Bước 2: ngữ nghĩa giữa các file.
                if (document.Currency != manifest.Currency)
                {
                    errors.Add(new PolicyValidationError($"{entry.Path}:$.currency", $"Tiền tệ {document.Currency} khác tiền tệ của bộ ({manifest.Currency})."));
                }

                if (policies.Count(policy => policy.Name == document.Name) > 1)
                {
                    errors.Add(new PolicyValidationError($"{entry.Path}:$.name", $"Tên chính sách '{document.Name}' trùng với file khác trong bộ."));
                }

                if (externalStrategyNames.Contains(document.Name))
                {
                    errors.Add(new PolicyValidationError($"{entry.Path}:$.name", $"Tên chính sách '{document.Name}' trùng tên strategy C# đã đăng ký."));
                }
            }
        }

        // Bước 3: liên kết của định tuyến.
        if (routing is not null)
        {
            var known = policies.Select(policy => policy.Name).Concat(namesOfInvalidFiles).Concat(externalStrategyNames).ToHashSet(StringComparer.Ordinal);
            errors.AddRange(PolicySetLinkValidator.Validate(routing, known, experimentSecretConfigured)
                .Select(error => error with { Path = $"{manifest.Routing.Path}:{error.Path}" }));
        }

        if (errors.Count > 0 || routing is null)
        {
            throw new PolicyValidationException(errors.Count > 0 ? errors : [new PolicyValidationError("$", "Không dựng được bộ chính sách.")]);
        }

        // Bước 4: băm và nội dung lưu trữ.
        return new PolicySet(
            manifest.SetVersion,
            Sha256Hex(source.ManifestBytes),
            manifest.Routing.Sha256,
            manifest,
            routing,
            policies,
            ContentJson(source, manifest));
    }

    /// <summary>SHA-256 hex chữ thường.</summary>
    /// <param name="bytes">Nội dung.</param>
    public static string Sha256Hex(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static byte[]? VerifiedBytes(PolicySource source, ManifestEntry entry, string path, List<PolicyValidationError> errors)
    {
        if (!source.Files.TryGetValue(entry.Path, out var bytes))
        {
            errors.Add(new PolicyValidationError($"{path}.path", $"Không có file '{entry.Path}' trong thư mục chính sách."));
            return null;
        }

        if (!string.Equals(Sha256Hex(bytes), entry.Sha256, StringComparison.Ordinal))
        {
            errors.Add(new PolicyValidationError($"{path}.sha256", $"SHA-256 của '{entry.Path}' không khớp manifest (file đã đổi mà chưa cập nhật manifest, hoặc đang ghi dở)."));
            return null;
        }

        return bytes;
    }

    private static string? LenientName(byte[] bytes)
    {
        try
        {
            using var json = Utf8Json.Parse(bytes);
            return json.RootElement.ValueKind == JsonValueKind.Object
                   && json.RootElement.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
                ? name.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static T? ParseFile<T>(string file, List<PolicyValidationError> errors, Func<T> parse) where T : class
    {
        try
        {
            return parse();
        }
        catch (PolicyValidationException exception)
        {
            errors.AddRange(exception.Errors.Select(error => error with { Path = $"{file}:{error.Path}" }));
            return null;
        }
    }

    private static string ContentJson(PolicySource source, PolicyManifest manifest)
    {
        var files = new JsonObject();
        foreach (var path in manifest.Policies.Select(entry => entry.Path).Prepend(manifest.Routing.Path))
        {
            files[path] = Encoding.UTF8.GetString(source.Files[path]);
        }

        return new JsonObject
        {
            ["manifest"] = Encoding.UTF8.GetString(source.ManifestBytes),
            ["files"] = files
        }.ToJsonString();
    }
}
