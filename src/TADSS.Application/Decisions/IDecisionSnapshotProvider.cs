namespace TADSS.Application.Decisions;

/// <summary>
/// Nguồn cấp <see cref="DecisionSnapshot"/> hiện hành. Mỗi request lấy <see cref="Current"/> đúng một lần ở đầu lần đánh giá mới
/// và chỉ dùng biến đó cho định tuyến, strategy, ghi nguồn gốc và shadow (K1).
/// </summary>
public interface IDecisionSnapshotProvider
{
    /// <summary>Snapshot hiện hành; đọc an toàn đa luồng, không bao giờ <c>null</c>.</summary>
    DecisionSnapshot Current { get; }
}
