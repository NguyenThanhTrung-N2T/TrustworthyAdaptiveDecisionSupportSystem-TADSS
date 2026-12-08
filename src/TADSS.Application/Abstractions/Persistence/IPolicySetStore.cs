using TADSS.Application.Exceptions;

namespace TADSS.Application.Abstractions.Persistence;

/// <summary>
/// Port lưu bộ chính sách đã nạp (<c>tadss.policy_sets</c>, Epic 6D K7) để cột <c>decision_executions.policy_set_id</c> trỏ được về
/// đúng nội dung đã dùng; hiện thực EF Core/PostgreSQL là <c>EfPolicySetStore</c> (đăng ký scoped).
/// <para>
/// <b>Chỉ ghi thêm:</b> không có method sửa hay xóa; bảng có trigger chặn <c>UPDATE</c>/<c>DELETE</c>/<c>TRUNCATE</c>.
/// </para>
/// </summary>
public interface IPolicySetStore
{
    /// <summary>
    /// Bảo đảm bộ chính sách có trong store và trả định danh của nó. Idempotent theo <see cref="PolicySetRecord.ContentSha256"/>:
    /// nội dung đã có thì trả id cũ, kể cả khi hai instance cùng ghi một lúc (vi phạm unique <c>23505</c> được bắt và đọc lại id).
    /// </summary>
    /// <param name="record">Bộ chính sách cần lưu.</param>
    /// <param name="cancellationToken">Token hủy của caller.</param>
    /// <returns>Định danh dòng <c>policy_sets</c> của nội dung này.</returns>
    /// <exception cref="PersistenceUnavailableException">Khi lưu trữ tạm thời không khả dụng.</exception>
    Task<Guid> EnsurePersistedAsync(PolicySetRecord record, CancellationToken cancellationToken);
}
