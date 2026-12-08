using TADSS.Policy.Facts;

namespace TADSS.Policy.Sets;

/// <summary>
/// Nội dung <c>manifest.json</c>: danh sách file của bộ chính sách kèm băm (bộ nạp chỉ chấp nhận bộ có mọi băm khớp, K7),
/// tiền tệ chung, mã lý do và khóa metadata khai báo thêm.
/// </summary>
/// <param name="SchemaVersion">Phiên bản schema (1).</param>
/// <param name="SetVersion">Phiên bản của cả bộ do người sửa đặt (ví dụ <c>2026-12-01.1</c>).</param>
/// <param name="Currency">Tiền tệ của mọi file chính sách trong bộ.</param>
/// <param name="ReasonCodes">Mã lý do khai báo thêm ngoài <see cref="PolicyReasonCodes.BuiltIn"/>.</param>
/// <param name="MetadataKeys">Khóa metadata được dùng trong điều kiện và kiểu của chúng.</param>
/// <param name="Routing">File định tuyến.</param>
/// <param name="Policies">Các file chính sách.</param>
public sealed record PolicyManifest(
    int SchemaVersion,
    string SetVersion,
    string Currency,
    IReadOnlySet<string> ReasonCodes,
    IReadOnlyDictionary<string, FieldType> MetadataKeys,
    ManifestEntry Routing,
    IReadOnlyList<ManifestEntry> Policies);
