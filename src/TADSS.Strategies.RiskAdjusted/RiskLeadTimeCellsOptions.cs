namespace TADSS.Strategies.RiskAdjusted;

/// <summary>
/// Bốn ô đặt trước cố định của một bảng rủi ro (bind từ <c>Tables:{Id}:LeadTimeCells</c>), theo số ngày nguyên (làm tròn xuống)
/// từ lúc gửi yêu cầu tới giờ bắt đầu sớm nhất của đơn: đặt sau giờ bắt đầu (số âm) vào ô đầu, quá 180 ngày vào ô cuối.
/// Lưới cố định: thiếu ô là lỗi cấu hình, ô lạ bị binder từ chối (bind với <c>ErrorOnUnknownConfiguration</c>).
/// </summary>
public sealed class RiskLeadTimeCellsOptions
{
    /// <summary>Đặt trước 0–7 ngày (gồm cả đặt sau giờ bắt đầu).</summary>
    public RiskCellOptions? Days0To7 { get; init; }

    /// <summary>Đặt trước 8–30 ngày.</summary>
    public RiskCellOptions? Days8To30 { get; init; }

    /// <summary>Đặt trước 31–90 ngày.</summary>
    public RiskCellOptions? Days31To90 { get; init; }

    /// <summary>Đặt trước 91–180 ngày (gồm cả trên 180 ngày).</summary>
    public RiskCellOptions? Days91To180 { get; init; }
}
