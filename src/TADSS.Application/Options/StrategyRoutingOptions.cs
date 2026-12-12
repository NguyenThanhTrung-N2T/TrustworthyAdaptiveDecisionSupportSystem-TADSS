namespace TADSS.Application.Options;

/// <summary>
/// Định tuyến strategy theo từng request (<c>Tadss:Routing</c>, A-01): duyệt <see cref="Rules"/> theo thứ tự, <b>rule đầu tiên khớp</b> được chọn;
/// không rule nào khớp thì dùng <see cref="DefaultStrategy"/>. Thay khóa strategy kích hoạt cũ của section <c>Tadss:Strategy</c> (A-03).
/// Nạp lại nóng khi cấu hình đổi (A-02, <c>StrategyRouter</c> theo dõi qua port <c>IRoutingRulesSource</c>); cấu hình sai lúc khởi động thì ứng dụng không khởi động.
/// </summary>
public sealed class StrategyRoutingOptions
{
    /// <summary>
    /// Tên section cấu hình trong appsettings.json.
    /// </summary>
    public const string SectionName = "Tadss:Routing";

    /// <summary>
    /// Strategy dùng khi không rule nào khớp (bắt buộc; khớp <c>IReservationDecisionStrategy.StrategyName</c>, không phân biệt hoa thường).
    /// </summary>
    public string DefaultStrategy { get; set; } = "DefaultDecisionStrategy";

    /// <summary>
    /// Các rule định tuyến theo thứ tự ưu tiên. Rỗng (mặc định) thì mọi request dùng <see cref="DefaultStrategy"/>.
    /// </summary>
    public List<RoutingRuleOptions> Rules { get; set; } = [];

    /// <summary>
    /// Bộ đếm của lịch sử khách được cộng lại để xét điều kiện <c>HasAdverseHistory</c> (tên trong <see cref="SupportedAdverseHistoryCounters"/>, không phân biệt hoa thường).
    /// Rỗng (mặc định) nghĩa là dùng <see cref="DefaultAdverseHistoryCounters"/>. Mã cố ý không khởi tạo sẵn: binder của .NET nối thêm phần tử vào danh sách có sẵn
    /// thay vì thay thế, nên biến môi trường sẽ sinh phần tử trùng.
    /// </summary>
    public List<string> AdverseHistoryCounters { get; set; } = [];

    /// <summary>Các bộ đếm hợp lệ của <see cref="AdverseHistoryCounters"/>, ánh xạ tới trường cùng tên trong lịch sử khách (<c>NoShowCount</c>…).</summary>
    public static IReadOnlyList<string> SupportedAdverseHistoryCounters { get; } = ["NoShow", "LateCancelled", "Cancelled", "PaymentExpired"];

    /// <summary>Bộ đếm mặc định khi <see cref="AdverseHistoryCounters"/> rỗng: không đến và hủy muộn (hủy sớm và hết hạn thanh toán không là thiệt hại).</summary>
    public static IReadOnlyList<string> DefaultAdverseHistoryCounters { get; } = ["NoShow", "LateCancelled"];
}
