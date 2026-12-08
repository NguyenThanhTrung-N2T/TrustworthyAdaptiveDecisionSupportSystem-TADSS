using TADSS.Policy.Facts;

namespace TADSS.Policy.Parsing;

/// <summary>Thông tin ngoài file cần để kiểm một file chính sách: khóa metadata được khai báo và tập mã lý do được dùng.</summary>
/// <param name="MetadataKeys">Khóa metadata (không gồm tiền tố <c>metadata.</c>) và kiểu, do manifest khai báo.</param>
/// <param name="AllowedReasonCodes">Mã lý do được dùng: <see cref="PolicyReasonCodes.BuiltIn"/> cộng mã manifest khai báo thêm.</param>
public sealed record PolicyParseContext(
    IReadOnlyDictionary<string, FieldType> MetadataKeys,
    IReadOnlySet<string> AllowedReasonCodes);
