namespace TADSS.Infrastructure.Persistence.Entities;

/// <summary>
/// Bộ chính sách đã nạp, ánh xạ 1-1 với <c>tadss.policy_sets</c> (Epic 6D, K7). Append-only (trigger <c>trg_ps_append_only</c>);
/// mỗi nội dung (theo <see cref="ContentSha256"/>) chỉ có một dòng.
/// </summary>
public class PolicySetEntity
{
    /// <summary>Khóa kỹ thuật, do cơ sở dữ liệu sinh; <c>decision_executions.policy_set_id</c> trỏ tới đây.</summary>
    public Guid Id { get; set; }

    /// <summary>Nhãn phiên bản bộ chính sách trong <c>manifest.json</c>.</summary>
    public string SetVersion { get; set; } = string.Empty;

    /// <summary>SHA-256 hex thường (64 ký tự) của nội dung (unique).</summary>
    public string ContentSha256 { get; set; } = string.Empty;

    /// <summary>Nội dung bộ chính sách (cột <c>jsonb</c>).</summary>
    public string Content { get; set; } = "{}";

    /// <summary>Thời điểm nạp lần đầu (UTC, offset 0).</summary>
    public DateTimeOffset CreatedAt { get; set; }
}
