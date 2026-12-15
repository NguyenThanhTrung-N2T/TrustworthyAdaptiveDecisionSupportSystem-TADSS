namespace TADSS.Strategies.RiskAdjusted;

/// <summary>
/// Một bảng rủi ro học offline (bind từ <c>Tadss:Strategies:RiskAdjusted:Tables:{Id}</c>): tiền tệ, bộ đếm thiệt hại và bộ đếm đơn
/// đã kết thúc của miền, ô gốc và bốn ô đặt trước. Mỗi miền tự khai báo bộ đếm: SmashCourt tính không đến + hủy muộn là thiệt hại,
/// khách sạn tính hủy. Tên bộ đếm khớp trường lịch sử khách của contract, bỏ hậu tố <c>Count</c>, không phân biệt hoa thường.
/// </summary>
public sealed class RiskTableOptions
{
    /// <summary>Các bộ đếm hợp lệ, ánh xạ tới trường cùng tên trong lịch sử khách (<c>CompletedCount</c>, <c>NoShowCount</c>…).</summary>
    public static IReadOnlyList<string> SupportedCounters { get; } = ["Completed", "NoShow", "Cancelled", "LateCancelled", "PaymentExpired"];

    /// <summary>Mã tiền tệ ISO 4217 (3 chữ cái in hoa) của dữ liệu học; đơn khác tiền tệ thì strategy giữ nguyên quyết định nền.</summary>
    public string Currency { get; init; } = string.Empty;

    /// <summary>
    /// Bộ đếm thiệt hại <c>k</c> của khách (không rỗng, không trùng, nằm trong <see cref="ExposureCounters"/> để <c>k ≤ n</c>).
    /// Mã cố ý không khởi tạo sẵn phần tử: binder của .NET nối thêm vào danh sách có sẵn nên biến môi trường sẽ sinh phần tử trùng.
    /// </summary>
    public List<string> LossCounters { get; init; } = [];

    /// <summary>Bộ đếm đơn đã kết thúc <c>n</c> của khách (không rỗng, không trùng). Hết hạn thanh toán không nên tính: đơn chưa bao giờ thành.</summary>
    public List<string> ExposureCounters { get; init; } = [];

    /// <summary>Ô gốc (toàn bộ dữ liệu học); bắt buộc, <c>N &gt; 0</c>.</summary>
    public RiskCellOptions? Root { get; init; }

    /// <summary>Bốn ô đặt trước; bắt buộc đủ bốn ô (ô không có dữ liệu để <c>N = K = 0</c>, khi đó p̂ của ô bằng p̂ của ô gốc).</summary>
    public RiskLeadTimeCellsOptions? LeadTimeCells { get; init; }

    /// <summary>Kiểm tra bảng; ném <see cref="ArgumentException"/> nêu đường dẫn khóa khi không hợp lệ.</summary>
    /// <param name="tableId">Id bảng (khóa trong <c>Tables</c>), dùng trong thông báo lỗi.</param>
    public void Validate(string tableId)
    {
        var path = $"Tables:{tableId}";
        if (Currency is not { Length: 3 } || !Currency.All(c => c is >= 'A' and <= 'Z'))
        {
            throw new ArgumentException($"{path}:Currency phải là mã ISO 4217 gồm 3 chữ cái in hoa.", nameof(Currency));
        }

        ValidateCounters(LossCounters, $"{path}:{nameof(LossCounters)}", nameof(LossCounters));
        ValidateCounters(ExposureCounters, $"{path}:{nameof(ExposureCounters)}", nameof(ExposureCounters));
        if (LossCounters.Any(loss => !ExposureCounters.Contains(loss, StringComparer.OrdinalIgnoreCase)))
        {
            throw new ArgumentException(
                $"{path}:{nameof(LossCounters)} phải nằm trong {nameof(ExposureCounters)} (đơn có thiệt hại cũng là đơn đã kết thúc, để k ≤ n).",
                nameof(LossCounters));
        }

        if (ValidateCell(Root, $"{path}:{nameof(Root)}").N == 0)
        {
            throw new ArgumentException($"{path}:{nameof(Root)}:N phải > 0 (p̂ của ô gốc là K / N).", nameof(Root));
        }

        if (LeadTimeCells is null)
        {
            throw new ArgumentException($"{path}:{nameof(LeadTimeCells)} bị thiếu (cần đủ bốn ô đặt trước).", nameof(LeadTimeCells));
        }

        var cellsPath = $"{path}:{nameof(LeadTimeCells)}";
        ValidateCell(LeadTimeCells.Days0To7, $"{cellsPath}:{nameof(RiskLeadTimeCellsOptions.Days0To7)}");
        ValidateCell(LeadTimeCells.Days8To30, $"{cellsPath}:{nameof(RiskLeadTimeCellsOptions.Days8To30)}");
        ValidateCell(LeadTimeCells.Days31To90, $"{cellsPath}:{nameof(RiskLeadTimeCellsOptions.Days31To90)}");
        ValidateCell(LeadTimeCells.Days91To180, $"{cellsPath}:{nameof(RiskLeadTimeCellsOptions.Days91To180)}");
    }

    private static void ValidateCounters(List<string>? counters, string path, string parameterName)
    {
        if (counters is null || counters.Count == 0)
        {
            throw new ArgumentException($"{path} không được rỗng.", parameterName);
        }

        if (counters.Any(counter => !SupportedCounters.Contains(counter, StringComparer.OrdinalIgnoreCase)))
        {
            throw new ArgumentException($"{path} chỉ được chứa bộ đếm trong: {string.Join(", ", SupportedCounters)}.", parameterName);
        }

        if (counters.Distinct(StringComparer.OrdinalIgnoreCase).Count() != counters.Count)
        {
            throw new ArgumentException($"{path} không được có bộ đếm trùng.", parameterName);
        }
    }

    private static RiskCellOptions ValidateCell(RiskCellOptions? cell, string path)
    {
        if (cell is null)
        {
            throw new ArgumentException($"{path} bị thiếu.", path);
        }

        if (cell.N < 0 || cell.K < 0)
        {
            throw new ArgumentException($"{path}: N và K phải ≥ 0.", path);
        }

        if (cell.K > cell.N)
        {
            throw new ArgumentException($"{path}: K phải ≤ N.", path);
        }

        return cell;
    }
}
