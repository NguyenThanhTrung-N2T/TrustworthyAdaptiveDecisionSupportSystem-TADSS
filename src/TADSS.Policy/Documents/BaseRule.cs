using TADSS.Policy.Conditions;

namespace TADSS.Policy.Documents;

/// <summary>Luật mức cọc cơ sở; luật khớp đầu tiên thắng, luật cuối không có điều kiện để bắt mọi trường hợp còn lại.</summary>
/// <param name="Name">Tên luật, duy nhất trong file.</param>
/// <param name="When">Điều kiện khớp; null chỉ ở luật cuối.</param>
/// <param name="Rate">Tỷ lệ cọc trong [0, 1].</param>
/// <param name="ReasonCode">Mã lý do.</param>
/// <param name="Reason">Lý do cho người đọc.</param>
public sealed record BaseRule(string Name, Condition? When, decimal Rate, string ReasonCode, string Reason);
