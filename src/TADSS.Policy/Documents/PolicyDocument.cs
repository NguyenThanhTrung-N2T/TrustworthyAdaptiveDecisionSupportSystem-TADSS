namespace TADSS.Policy.Documents;

/// <summary>
/// Một file chính sách (schema v1) đã đọc và kiểm: cổng từ chối, cổng duyệt, luật mức cọc cơ sở, điều chỉnh và giới hạn.
/// Thứ tự đánh giá (C1): cổng từ chối trước, rồi cổng duyệt, trong mỗi nhóm luật khớp đầu tiên thắng; không khớp cổng nào thì
/// lấy luật cơ sở khớp đầu tiên, áp lần lượt mọi điều chỉnh khớp, cuối cùng làm tròn theo bước và chặn trong giới hạn.
/// </summary>
/// <param name="SchemaVersion">Phiên bản schema của file (đợt A: 1).</param>
/// <param name="Name">Tên chính sách, dùng làm <c>strategyName</c>.</param>
/// <param name="Version">Phiên bản chính sách, dùng làm <c>strategyVersion</c>.</param>
/// <param name="Currency">Tiền tệ áp dụng; request khác tiền tệ nhận cọc 100 % mã <c>POLICY_NOT_APPLICABLE</c>.</param>
/// <param name="RejectGates">Cổng từ chối.</param>
/// <param name="ApprovalGates">Cổng chờ duyệt.</param>
/// <param name="Base">Luật mức cọc cơ sở; luật cuối không có điều kiện.</param>
/// <param name="Adjustments">Điều chỉnh mức cọc, áp theo thứ tự khai báo.</param>
/// <param name="Bounds">Sàn, trần và bước làm tròn của mức cọc.</param>
public sealed record PolicyDocument(
    int SchemaVersion,
    string Name,
    string Version,
    string Currency,
    IReadOnlyList<GateRule> RejectGates,
    IReadOnlyList<GateRule> ApprovalGates,
    IReadOnlyList<BaseRule> Base,
    IReadOnlyList<Adjustment> Adjustments,
    DepositBounds Bounds);
