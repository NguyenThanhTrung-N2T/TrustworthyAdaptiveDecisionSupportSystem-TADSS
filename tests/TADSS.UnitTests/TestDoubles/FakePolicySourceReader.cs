using TADSS.Application.Abstractions.Policies;
using TADSS.Policy.Sets;

namespace TADSS.UnitTests.TestDoubles;

/// <summary>
/// <see cref="IPolicySourceReader"/> giả viết tay: trả <see cref="Source"/> hiện tại (test đổi giữa các lần nạp) hoặc ném <see cref="Failure"/>
/// khi được đặt; đếm số lần đọc.
/// </summary>
internal sealed class FakePolicySourceReader : IPolicySourceReader
{
    private int _readCount;

    public FakePolicySourceReader(PolicySource source)
    {
        Source = source;
    }

    /// <summary>Nội dung thư mục chính sách mà lần đọc kế tiếp trả về.</summary>
    public PolicySource Source { get; set; }

    /// <summary>Khi đặt thì lần đọc kế tiếp ném lỗi này (mô phỏng thiếu file, lỗi I/O).</summary>
    public Exception? Failure { get; set; }

    /// <summary>Việc chạy ở đầu mỗi lần đọc (ví dụ hủy token của caller giữa lúc đọc).</summary>
    public Action? OnRead { get; set; }

    /// <summary>Số lần <see cref="ReadAsync"/> được gọi.</summary>
    public int ReadCount => Volatile.Read(ref _readCount);

    public Task<PolicySource> ReadAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _readCount);
        OnRead?.Invoke();
        return Failure is { } failure ? Task.FromException<PolicySource>(failure) : Task.FromResult(Source);
    }
}
