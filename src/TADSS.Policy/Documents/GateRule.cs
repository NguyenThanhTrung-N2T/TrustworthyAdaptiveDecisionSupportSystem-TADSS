using TADSS.Policy.Conditions;

namespace TADSS.Policy.Documents;

/// <summary>Cổng từ chối hoặc cổng chờ duyệt: khớp điều kiện thì quyết định ngay, không tính mức cọc.</summary>
/// <param name="Name">Tên luật, duy nhất trong file.</param>
/// <param name="When">Điều kiện khớp.</param>
/// <param name="ReasonCode">Mã lý do của quyết định.</param>
/// <param name="Reason">Lý do cho người đọc; chỗ giữ <c>{trường}</c> được thay bằng giá trị của request.</param>
/// <param name="Recommendations">Khuyến nghị kèm theo (chỉ cổng duyệt có).</param>
public sealed record GateRule(
    string Name,
    Condition When,
    string ReasonCode,
    string Reason,
    IReadOnlyList<RecommendationSpec> Recommendations);
