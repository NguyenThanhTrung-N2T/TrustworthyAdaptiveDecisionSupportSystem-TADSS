using TADSS.Application.Abstractions.Persistence;

namespace TADSS.UnitTests.TestDoubles;

/// <summary>
/// <see cref="IPolicySetStore"/> giả viết tay: idempotent theo <see cref="PolicySetRecord.ContentSha256"/> như hiện thực thật, ghi lại các bản ghi nhận được;
/// <see cref="OnEnsure"/> chạy ngay khi được gọi (để test chứng minh thứ tự "ghi trước, hoán đổi sau") và <see cref="Failure"/> mô phỏng lỗi lưu trữ.
/// </summary>
internal sealed class FakePolicySetStore : IPolicySetStore
{
    private readonly Dictionary<string, Guid> _idsBySha = new(StringComparer.Ordinal);
    private readonly List<PolicySetRecord> _records = [];

    /// <summary>Việc chạy ở đầu mỗi lần gọi, trước khi trả kết quả.</summary>
    public Action? OnEnsure { get; set; }

    /// <summary>Khi đặt thì mỗi lần gọi ném lỗi này.</summary>
    public Exception? Failure { get; set; }

    /// <summary>Id trả cho lần gọi thành công gần nhất; <c>null</c> khi chưa có.</summary>
    public Guid? LastId { get; private set; }

    /// <summary>Các bản ghi đã nhận (kể cả lần gọi lại cùng nội dung).</summary>
    public IReadOnlyList<PolicySetRecord> Records => _records;

    public Task<Guid> EnsurePersistedAsync(PolicySetRecord record, CancellationToken cancellationToken)
    {
        OnEnsure?.Invoke();
        _records.Add(record);
        if (Failure is { } failure)
        {
            return Task.FromException<Guid>(failure);
        }

        if (!_idsBySha.TryGetValue(record.ContentSha256, out var id))
        {
            id = Guid.NewGuid();
            _idsBySha[record.ContentSha256] = id;
        }

        LastId = id;
        return Task.FromResult(id);
    }
}
