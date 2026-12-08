using TADSS.Application.Strategies;

namespace TADSS.Application.Decisions;

/// <summary>
/// Kết quả định tuyến của một <see cref="DecisionSnapshot"/> cho một request: strategy được chọn kèm tên rule đã khớp và nguồn gốc thí nghiệm.
/// </summary>
/// <param name="Strategy">Strategy được chọn (kèm fingerprint tham số).</param>
/// <param name="RuleName">Tên rule đã khớp; <c>null</c> khi dùng strategy mặc định. Chỉ đi vào log/trace, không lưu DB.</param>
/// <param name="ExperimentId">Thí nghiệm đã phân nhóm request; <c>null</c> khi không thuộc thí nghiệm nào. Ghi vào cột <c>experiment_id</c>.</param>
/// <param name="Arm">Nhánh thí nghiệm của request; có ⇔ <paramref name="ExperimentId"/> có. Ghi vào cột <c>arm</c>.</param>
public sealed record SnapshotRoute(RegisteredStrategy Strategy, string? RuleName, string? ExperimentId, string? Arm);
