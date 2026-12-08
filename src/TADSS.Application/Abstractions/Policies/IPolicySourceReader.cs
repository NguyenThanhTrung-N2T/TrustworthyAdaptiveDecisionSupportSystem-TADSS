using TADSS.Policy.Sets;

namespace TADSS.Application.Abstractions.Policies;

/// <summary>
/// Port đọc nội dung thô của một bộ chính sách (manifest và các file nó liệt kê) từ nơi lưu; hiện thực đọc thư mục ở <c>Infrastructure/Policies</c>.
/// Chỉ đọc byte nguyên văn, KHÔNG kiểm hợp lệ (việc đó của <c>PolicySetBuilder</c> trong bộ nạp).
/// </summary>
public interface IPolicySourceReader
{
    /// <summary>
    /// Đọc manifest và các file mà manifest liệt kê. Nơi lưu không đọc được (thiếu manifest, thiếu file, lỗi I/O, đường dẫn ra ngoài thư mục) thì ném exception;
    /// bộ nạp coi mọi exception (trừ hủy) là bộ bị từ chối.
    /// </summary>
    /// <param name="cancellationToken">Token hủy của caller.</param>
    Task<PolicySource> ReadAsync(CancellationToken cancellationToken);
}
