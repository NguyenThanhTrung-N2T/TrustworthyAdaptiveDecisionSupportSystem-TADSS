using Shared.DecisionContractSDK.Decisions;

namespace TADSS.Strategies.RiskAdjusted;

/// <summary>
/// Công thức của <see cref="RiskAdjustedDecisionStrategy"/> (Beta–Binomial theo tầng, hàm thuần trên <see cref="decimal"/>):
/// <c>p̂_ô = (k_ô + M·p̂_gốc) / (n_ô + M)</c>; <c>p̂_khách = (k + MCustomer·p̂_ô) / (n + MCustomer)</c>;
/// <c>r_risk = RLo + (RHi − RLo)·clamp((p̂_khách − PLo) / (PHi − PLo), 0, 1)</c>; tỷ lệ cuối <c>max(r_nền, r_risk)</c> làm tròn
/// nửa lên tới 4 chữ số thập phân (rủi ro chỉ đẩy cọc lên). Thứ tự phép tính giống bản Python của công cụ đánh giá để hai bên cho cùng
/// kết quả. Stateless, thread-safe.
/// </summary>
public sealed class RiskScorer
{
    /// <summary>Số chữ số thập phân của điểm rủi ro trả ra ở <c>riskAssessment</c> và <c>reasons</c> (chỉ để hiển thị; công thức dùng số đầy đủ).</summary>
    public const int RiskScoreDecimals = 4;

    private readonly decimal _pLo;
    private readonly decimal _pHi;
    private readonly decimal _rLo;
    private readonly decimal _rHi;
    private readonly decimal _m;
    private readonly decimal _mCustomer;

    /// <summary>Khởi tạo từ tham số ánh xạ của options (options được kiểm tra bằng <see cref="RiskAdjustedStrategyOptions.Validate"/>).</summary>
    /// <param name="options">Tham số strategy.</param>
    /// <exception cref="ArgumentException">Khi tham số không hợp lệ.</exception>
    public RiskScorer(RiskAdjustedStrategyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        _pLo = options.PLo;
        _pHi = options.PHi;
        _rLo = options.RLo;
        _rHi = options.RHi;
        _m = options.M;
        _mCustomer = options.MCustomer;
    }

    /// <summary>p̂ của một ô đặt trước, kéo về p̂ của ô gốc với độ mạnh <c>M</c> (ô không có dữ liệu cho đúng p̂ của ô gốc).</summary>
    /// <param name="table">Bảng rủi ro.</param>
    /// <param name="leadTimeCellIndex">Chỉ số ô đặt trước (<see cref="RiskTable.LeadTimeCellIndex"/>).</param>
    public decimal CellProbability(RiskTable table, int leadTimeCellIndex)
    {
        ArgumentNullException.ThrowIfNull(table);
        var rootProbability = (decimal)table.RootK / table.RootN;
        var (n, k) = table.LeadTimeCell(leadTimeCellIndex);
        return (k + _m * rootProbability) / (n + _m);
    }

    /// <summary>p̂ của khách: tần suất thiệt hại <c>k / n</c> kéo về p̂ của ô với độ mạnh <c>MCustomer</c>.</summary>
    /// <param name="cellProbability">p̂ của ô đặt trước.</param>
    /// <param name="settled">Số đơn đã kết thúc của khách (<c>n</c>).</param>
    /// <param name="adverse">Số thiệt hại của khách (<c>k</c>, 0 ≤ k ≤ n).</param>
    /// <exception cref="ArgumentOutOfRangeException">Khi không thỏa 0 ≤ k ≤ n.</exception>
    public decimal CustomerProbability(decimal cellProbability, decimal settled, decimal adverse)
    {
        if (adverse < 0m || adverse > settled)
        {
            throw new ArgumentOutOfRangeException(nameof(adverse), adverse, "Cần 0 ≤ k ≤ n.");
        }

        return (adverse + _mCustomer * cellProbability) / (settled + _mCustomer);
    }

    /// <summary>Tỷ lệ cọc theo rủi ro (chưa làm tròn): nội suy tuyến tính từ <c>RLo</c> tới <c>RHi</c> khi p̂ đi từ <c>PLo</c> tới <c>PHi</c>.</summary>
    /// <param name="customerProbability">p̂ của khách.</param>
    public decimal RiskRate(decimal customerProbability)
    {
        var position = Math.Min(Math.Max((customerProbability - _pLo) / (_pHi - _pLo), 0m), 1m);
        return _rLo + (_rHi - _rLo) * position;
    }

    /// <summary>
    /// Tỷ lệ cuối: <c>max(r_nền, r_risk)</c> làm tròn nửa lên tới 4 chữ số thập phân; không bao giờ thấp hơn nền. Nền được trả nguyên,
    /// không làm tròn (với nền tối đa 4 chữ số thập phân, kết quả trùng hệt việc làm tròn <c>max</c>; nền nhiều chữ số hơn cũng không bị hạ).
    /// </summary>
    /// <param name="baseRate">Tỷ lệ cọc của quyết định nền.</param>
    /// <param name="riskRate">Tỷ lệ theo rủi ro (<see cref="RiskRate"/>).</param>
    public static decimal FinalRate(decimal baseRate, decimal riskRate) =>
        riskRate <= baseRate ? baseRate : Math.Max(baseRate, RoundRate(riskRate));

    /// <summary>Làm tròn nửa lên (với số dương) tới 4 chữ số thập phân, như <c>ROUND_HALF_UP</c> của bản Python.</summary>
    /// <param name="value">Giá trị cần làm tròn.</param>
    public static decimal RoundRate(decimal value) =>
        decimal.Round(value, RiskAdjustedStrategyOptions.MaxRateDecimals, MidpointRounding.AwayFromZero);

    /// <summary>Điểm rủi ro để hiển thị: p̂ làm tròn nửa lên tới <see cref="RiskScoreDecimals"/> chữ số.</summary>
    /// <param name="customerProbability">p̂ của khách.</param>
    public static decimal RoundRiskScore(decimal customerProbability) =>
        decimal.Round(customerProbability, RiskScoreDecimals, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Số lần đến chơi đầy đủ thêm <c>Z</c> nhỏ nhất (0..<see cref="RiskAssessment.MaxCompletionsToBaseRate"/>) để tỷ lệ cuối với
    /// <c>n + Z</c> (giữ nguyên <c>k</c>) về bằng nền, tính bằng vòng lặp đúng công thức và làm tròn; 0 = hiện không bị nâng;
    /// <c>null</c> = cần nhiều hơn mức chặn.
    /// </summary>
    /// <param name="cellProbability">p̂ của ô đặt trước.</param>
    /// <param name="baseRate">Tỷ lệ cọc của quyết định nền.</param>
    /// <param name="settled">Số đơn đã kết thúc của khách.</param>
    /// <param name="adverse">Số thiệt hại của khách.</param>
    public int? CompletionsToBaseRate(decimal cellProbability, decimal baseRate, decimal settled, decimal adverse)
    {
        for (var extra = 0; extra <= RiskAssessment.MaxCompletionsToBaseRate; extra++)
        {
            if (FinalRate(baseRate, RiskRate(CustomerProbability(cellProbability, settled + extra, adverse))) <= baseRate)
            {
                return extra;
            }
        }

        return null;
    }
}
