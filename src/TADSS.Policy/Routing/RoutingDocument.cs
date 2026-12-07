namespace TADSS.Policy.Routing;

/// <summary>
/// Nội dung <c>routing.json</c>: thí nghiệm (nếu có) xét trước, rồi luật khớp đầu tiên, cuối cùng là <see cref="Default"/>.
/// Tên strategy là tên file chính sách hoặc tên strategy C# đã đăng ký.
/// </summary>
/// <param name="SchemaVersion">Phiên bản schema (1).</param>
/// <param name="Default">Strategy khi không thí nghiệm hay luật nào khớp.</param>
/// <param name="Rules">Luật định tuyến theo thứ tự.</param>
/// <param name="Experiment">Thí nghiệm, null khi không có.</param>
public sealed record RoutingDocument(int SchemaVersion, string Default, IReadOnlyList<RoutingRule> Rules, Experiment? Experiment);
