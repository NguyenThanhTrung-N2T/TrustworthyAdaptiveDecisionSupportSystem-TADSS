namespace TADSS.Application.Abstractions.Persistence;

/// <summary>
/// Một bộ chính sách đã nạp, lưu nguyên văn ở <c>tadss.policy_sets</c> (Epic 6D, K7) để mọi quyết định truy được về đúng nội dung đã dùng.
/// Bảng chỉ ghi thêm; một nội dung (theo <see cref="ContentSha256"/>) chỉ có một dòng.
/// </summary>
/// <param name="SetVersion">Nhãn phiên bản bộ chính sách trong <c>manifest.json</c> (≤ 64 ký tự).</param>
/// <param name="ContentSha256">SHA-256 hex thường (64 ký tự) của nội dung bộ chính sách; khóa idempotency của bảng.</param>
/// <param name="ContentJson">Nội dung bộ chính sách dạng JSON (cột <c>jsonb</c>), giữ nguyên văn từng file để băm lại ra đúng giá trị cũ.</param>
/// <param name="CreatedAt">Thời điểm runtime nạp bộ chính sách lần đầu (UTC, offset 0, cắt tới micro giây).</param>
public sealed record PolicySetRecord(
    string SetVersion,
    string ContentSha256,
    string ContentJson,
    DateTimeOffset CreatedAt);
