namespace TADSS.Application.Decisions;

/// <summary>
/// Giữ snapshot hiện hành và cho thay nguyên khối bằng một tham chiếu (<see cref="Volatile"/>): request đang chạy giữ snapshot đã lấy,
/// request mới thấy snapshot mới. Singleton.
/// </summary>
public sealed class DecisionSnapshotHolder : IDecisionSnapshotProvider
{
    private DecisionSnapshot _current;

    /// <summary>Khởi tạo holder với snapshot đầu tiên.</summary>
    /// <param name="initial">Snapshot khởi đầu (legacy khi cờ chính sách tắt).</param>
    public DecisionSnapshotHolder(DecisionSnapshot initial)
    {
        _current = initial ?? throw new ArgumentNullException(nameof(initial));
    }

    /// <inheritdoc />
    public DecisionSnapshot Current => Volatile.Read(ref _current);

    /// <summary>Thay snapshot hiện hành; request đã lấy snapshot cũ không bị ảnh hưởng.</summary>
    /// <param name="next">Snapshot mới (đã dựng đầy đủ và kiểm hợp lệ).</param>
    public void Swap(DecisionSnapshot next)
    {
        ArgumentNullException.ThrowIfNull(next);
        Volatile.Write(ref _current, next);
    }
}
