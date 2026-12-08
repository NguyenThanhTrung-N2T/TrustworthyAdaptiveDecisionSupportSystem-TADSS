using System.Text.Json;

namespace TADSS.Policy.Parsing;

/// <summary>Đọc JSON nghiêm ngặt dùng chung cho mọi file của bộ chính sách: bỏ BOM UTF-8, cấm chú thích và dấu phẩy thừa.</summary>
internal static class Utf8Json
{
    private static readonly JsonDocumentOptions Options = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 64
    };

    /// <summary>Bỏ BOM UTF-8 ở đầu (trình soạn thảo trên Windows hay thêm).</summary>
    public static ReadOnlySpan<byte> WithoutBom(ReadOnlySpan<byte> utf8) =>
        utf8.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? utf8[3..] : utf8;

    /// <summary>Đọc JSON; ném <see cref="JsonException"/> khi sai cú pháp.</summary>
    public static JsonDocument Parse(ReadOnlySpan<byte> utf8) => JsonDocument.Parse(WithoutBom(utf8).ToArray(), Options);
}
