using TADSS.Policy.Conditions;

namespace TADSS.Policy.Documents;

/// <summary>Điều chỉnh tỷ lệ cọc khi khớp điều kiện; mọi điều chỉnh khớp được áp theo thứ tự khai báo.</summary>
/// <param name="Name">Tên luật, duy nhất trong file.</param>
/// <param name="When">Điều kiện khớp.</param>
/// <param name="Op">Phép điều chỉnh.</param>
/// <param name="Value">Tham số của phép điều chỉnh.</param>
/// <param name="ReasonCode">Mã lý do, thành mã của quyết định khi điều chỉnh làm đổi tỷ lệ.</param>
/// <param name="Reason">Lý do cho người đọc.</param>
public sealed record Adjustment(string Name, Condition When, AdjustmentOperation Op, decimal Value, string ReasonCode, string Reason);
