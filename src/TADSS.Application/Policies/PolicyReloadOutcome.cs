namespace TADSS.Application.Policies;

/// <summary>Kết quả một lần nạp bộ chính sách của <see cref="PolicySnapshotLoader"/>.</summary>
public enum PolicyReloadOutcome
{
    /// <summary>Bộ mới đã được lưu và đặt làm snapshot hiện hành.</summary>
    Activated,

    /// <summary>Nội dung giống bộ đang hiệu lực; không làm gì.</summary>
    Unchanged,

    /// <summary>Bộ không đọc được hoặc không hợp lệ; giữ snapshot cũ.</summary>
    Rejected,

    /// <summary>Bộ hợp lệ nhưng chưa lưu được vào kho; giữ snapshot cũ (không có snapshot trỏ tới bộ chưa ghi).</summary>
    PersistenceFailed,
}
