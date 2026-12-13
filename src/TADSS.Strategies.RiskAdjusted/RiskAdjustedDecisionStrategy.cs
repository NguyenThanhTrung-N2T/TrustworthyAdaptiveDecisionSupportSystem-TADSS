using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using Shared.DecisionContractSDK.Interfaces;

namespace TADSS.Strategies.RiskAdjusted;

/// <summary>
/// Strategy rủi ro 1.0.0 — nâng cọc cho khách có thiệt hại của chính mình (không đến, hủy muộn… theo bộ đếm của bảng) dựa trên rủi ro
/// ước lượng từ bảng học offline; không bao giờ hạ cọc dưới mức nền, không đổi trạng thái của nền. Strategy nền (Default) nhận qua hàm
/// khởi tạo. Thứ tự xử lý: (1) gọi nền, nền <c>REJECTED</c> / <c>NEED_APPROVAL</c> ⇒ trả nguyên; (2) khách vãng lai, không có lịch sử
/// hoặc không có thiệt hại ⇒ trả nguyên nền; (3) tiền tệ của đơn khác tiền tệ của bảng ⇒ trả nền kèm lý do bỏ qua; (4) tính p̂ và
/// <c>r = max(r_nền, r_risk)</c> làm tròn 4 chữ số (thiệt hại có sự kiện có ngày nhẹ dần theo <see cref="RiskAdjustedStrategyOptions.HalfLifeDays"/>,
/// <c>n</c> không suy giảm); nâng thì mã lý do <see cref="RiskAdjustedDepositReasonCode"/> kèm
/// <see cref="RiskAssessment"/>, không nâng thì giữ mã lý do của nền. Không cache, không đọc đồng hồ, không I/O, stateless và
/// thread-safe; nền ném lỗi thì lỗi lan ra để runtime lùi về cọc 100 %.
/// </summary>
public sealed class RiskAdjustedDecisionStrategy : IReservationDecisionStrategy
{
    /// <summary>
    /// Mã lý do của quyết định bị nâng cọc theo rủi ro. Đặt ở project strategy, không thêm vào <c>ReasonCodes</c> của SDK
    /// (bề mặt public đã đóng băng; contract cho phép mã lý do mới, INTEGRATION_SPEC Mục 6).
    /// </summary>
    public const string RiskAdjustedDepositReasonCode = "RISK_ADJUSTED_DEPOSIT";

    private readonly IReservationDecisionStrategy _baseStrategy;
    private readonly RiskTable _table;
    private readonly RiskScorer _scorer;
    private readonly int _noShowReviewThreshold;
    private readonly int _paymentExpiryRejectThreshold;
    private readonly decimal _minimumRiskRate;
    private readonly int _halfLifeDays;

    /// <summary>Khởi tạo strategy với tham số đã kiểm tra, strategy nền và ngưỡng của strategy nền.</summary>
    /// <param name="options">Tham số và bảng rủi ro.</param>
    /// <param name="baseStrategy">Strategy nền (Default) cho mức cọc nền và trạng thái quyết định.</param>
    /// <param name="noShowReviewThreshold">Ngưỡng số lần không đến cần duyệt của strategy nền (≥ 1), chỉ dùng cho dòng "còn bao nhiêu lần nữa".</param>
    /// <param name="paymentExpiryRejectThreshold">Ngưỡng số lần hết hạn thanh toán bị từ chối của strategy nền (0 = tắt), chỉ dùng cho dòng "còn bao nhiêu lần nữa".</param>
    /// <exception cref="ArgumentException">Khi tham số hoặc bảng không hợp lệ.</exception>
    public RiskAdjustedDecisionStrategy(
        RiskAdjustedStrategyOptions options,
        IReservationDecisionStrategy baseStrategy,
        int noShowReviewThreshold,
        int paymentExpiryRejectThreshold)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(baseStrategy);
        ArgumentOutOfRangeException.ThrowIfLessThan(noShowReviewThreshold, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(paymentExpiryRejectThreshold);

        _scorer = new RiskScorer(options);
        var (tableId, tableOptions) = options.ResolveActiveTable();
        _table = new RiskTable(tableId, tableOptions);
        _baseStrategy = baseStrategy;
        _noShowReviewThreshold = noShowReviewThreshold;
        _paymentExpiryRejectThreshold = paymentExpiryRejectThreshold;
        _minimumRiskRate = options.RLo;
        _halfLifeDays = options.HalfLifeDays;
    }

    /// <inheritdoc />
    public string StrategyName => nameof(RiskAdjustedDecisionStrategy);

    /// <inheritdoc />
    public string StrategyVersion => "1.0.0";

    /// <summary>Luôn không cache: quyết định phụ thuộc <c>requestedAt</c> (ô đặt trước, và qua strategy nền) mà khóa cache bỏ trường này.</summary>
    public StrategyCachePolicy CachePolicy => StrategyCachePolicy.Disabled;

    /// <summary>Bảng rủi ro đang dùng (theo <see cref="RiskAdjustedStrategyOptions.ActiveTable"/>).</summary>
    public RiskTable Table => _table;

    /// <inheritdoc />
    public async Task<StrategyDecision> EvaluateAsync(Reservation reservation, DecisionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        var baseDecision = await _baseStrategy.EvaluateAsync(reservation, context, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Strategy nền {_baseStrategy.StrategyName} trả quyết định null.");
        return Adjust(reservation, baseDecision);
    }

    private StrategyDecision Adjust(Reservation reservation, StrategyDecision baseDecision)
    {
        // (1) Chỉ nâng tỷ lệ của quyết định APPROVED; không bao giờ đổi REJECTED / NEED_APPROVAL
        if (baseDecision.Status != DecisionStatus.APPROVED || baseDecision.DepositRate is not { } baseRate)
        {
            return baseDecision;
        }

        // (2) Không có bằng chứng thiệt hại của chính khách ⇒ trả nguyên nền, cả mã lý do
        var customer = reservation.Customer;
        if (customer.IsGuest || customer.History is not { } history)
        {
            return baseDecision;
        }

        var adverse = _table.AdverseCount(history);
        if (adverse == 0)
        {
            return baseDecision;
        }

        // (3) Bảng học trên dữ liệu một tiền tệ; đơn tiền tệ khác thì không áp được
        if (!string.Equals(reservation.Currency, _table.Currency, StringComparison.Ordinal))
        {
            return Rebuild(baseDecision, baseRate, baseDecision.ReasonCode,
            [
                .. baseDecision.Reasons,
                $"Bỏ qua bảng rủi ro {_table.Id}: tiền tệ của đơn ({reservation.Currency}) khác tiền tệ của bảng ({_table.Currency}); giữ nguyên quyết định nền."
            ]);
        }

        // (4) Hồ sơ rủi ro: ô đặt trước theo khoảng từ lúc gửi yêu cầu tới giờ bắt đầu sớm nhất
        var settled = _table.SettledCount(history);
        var cellIndex = RiskTable.LeadTimeCellIndex(reservation.EarliestStart - reservation.RequestedAt);
        var cellProbability = _scorer.CellProbability(_table, cellIndex);
        // Thiệt hại cũ nhẹ dần theo tuổi (chỉ khi request có sự kiện có ngày); n không suy giảm; Z giữ nguyên tuổi các sự kiện đã có
        var adverseWeight = _table.WeightedAdverseCount(history, reservation.RequestedAt, _halfLifeDays);
        var customerProbability = _scorer.CustomerProbability(cellProbability, settled, adverseWeight);
        var riskRate = _scorer.RiskRate(customerProbability);
        var rate = RiskScorer.FinalRate(baseRate, riskRate);
        var raised = rate > baseRate;
        var completions = raised ? _scorer.CompletionsToBaseRate(cellProbability, baseRate, settled, adverseWeight) : 0;

        var assessment = new RiskReasonWriter.Assessment(
            cellIndex, settled, adverse, adverseWeight, _halfLifeDays, customerProbability, baseRate, riskRate, rate, completions, _minimumRiskRate);
        IReadOnlyList<string> reasons =
        [
            .. baseDecision.Reasons,
            .. RiskReasonWriter.Write(_table, assessment, reservation, history, _noShowReviewThreshold, _paymentExpiryRejectThreshold)
        ];

        if (!raised)
        {
            return Rebuild(baseDecision, baseRate, baseDecision.ReasonCode, reasons);
        }

        var riskAssessment = new RiskAssessment(
            baseRate,
            RiskScorer.RoundRiskScore(customerProbability),
            Saturate(adverse),
            Saturate(settled),
            history.Events.FirstOrDefault(item => _table.IsLoss(item.Type))?.OccurredAt,
            completions);
        return StrategyDecision.Approve(rate, RiskAdjustedDepositReasonCode, reasons).WithRiskAssessment(riskAssessment);
    }

    // Giữ tỷ lệ, mã lý do và số liệu giải thích (nếu nền có) của nền, chỉ thay danh sách lý do
    private static StrategyDecision Rebuild(StrategyDecision baseDecision, decimal baseRate, string reasonCode, IReadOnlyList<string> reasons)
    {
        var decision = StrategyDecision.Approve(baseRate, reasonCode, reasons);
        return baseDecision.RiskAssessment is { } assessment ? decision.WithRiskAssessment(assessment) : decision;
    }

    // Tổng bộ đếm (mỗi bộ đếm là int) có thể vượt int ở đầu vào cực đoan; số liệu giải thích chặn ở int.MaxValue, công thức dùng số đầy đủ
    private static int Saturate(long count) => (int)Math.Min(count, int.MaxValue);
}
