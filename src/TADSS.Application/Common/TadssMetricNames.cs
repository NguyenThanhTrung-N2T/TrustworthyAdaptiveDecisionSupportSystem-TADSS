using Shared.DecisionContractSDK.Common;

namespace TADSS.Application.Common;

/// <summary>
/// Nơi <b>duy nhất</b> khai báo tên meter, tên instrument, tên nhãn, giá trị nhãn và biên histogram của runtime (A-10, O-05).
/// Mã khác chỉ tham chiếu hằng ở đây, không viết literal tên metric; dashboard Grafana chỉ được tham chiếu metric có trong
/// <see cref="AllInstrumentNames"/> (OB-1).
/// </summary>
public static class TadssMetricNames
{
    /// <summary>Tên meter của runtime.</summary>
    public const string MeterName = "TADSS.Runtime";

    /// <summary>Đơn vị của mọi histogram thời gian.</summary>
    public const string UnitMilliseconds = "ms";

    // ── Instrument ───────────────────────────────────────────────────────────────

    /// <summary>Counter: số lần nạp lại cấu hình thất bại (giữ cấu hình cũ), nhãn <see cref="LabelSection"/>.</summary>
    public const string ConfigReloadFailures = "tadss.config.reload_failures";

    /// <summary>Counter: số lượt chạy strategy bị bỏ rơi vì token hủy khi strategy chưa xong, nhãn <see cref="LabelStrategy"/>.</summary>
    public const string StrategyAbandoned = "tadss.strategy.abandoned";

    /// <summary>Counter: số lần tra cache strategy, nhãn <see cref="LabelResult"/> (<see cref="CacheResultHit"/>, <see cref="CacheResultMiss"/>, <see cref="CacheResultBypass"/>).</summary>
    public const string CacheRequests = "tadss.cache.requests";

    /// <summary>Counter: số việc shadow bị bỏ vì hàng đợi đầy, nhãn <see cref="LabelReason"/>.</summary>
    public const string ShadowDropped = "tadss.shadow.dropped";

    /// <summary>Counter: số lần chạy shadow, nhãn <see cref="LabelOutcome"/> (<see cref="ShadowOutcomeRecorded"/>, <see cref="ShadowOutcomeFailed"/>).</summary>
    public const string ShadowExecutions = "tadss.shadow.executions";

    /// <summary>
    /// Counter: mỗi bản <c>PRIMARY</c> mới của chính request, nhãn <see cref="LabelStatus"/>, <see cref="LabelStrategy"/>, <see cref="LabelExecutionType"/>,
    /// <see cref="LabelReasonCode"/> (gom về <see cref="KnownReasonCodes"/> hoặc <see cref="ReasonCodeOther"/>).
    /// </summary>
    public const string Decisions = "tadss.decisions";

    /// <summary>
    /// Histogram (0–1, không đơn vị): mức cọc của mỗi bản ghi <c>APPROVED</c> mới, nhãn <see cref="LabelStrategy"/>, <see cref="LabelRole"/>
    /// (<c>PRIMARY</c> / <c>SHADOW</c>), <see cref="LabelExecutionType"/>; biên ở <see cref="DepositRateBucketBoundaries"/> (P6-88).
    /// </summary>
    public const string DecisionDepositRate = "tadss.decision.deposit_rate";

    /// <summary>
    /// Counter: mỗi lần so bản <c>SHADOW</c> với bản <c>PRIMARY</c> của cùng request, nhãn <see cref="LabelPrimaryStrategy"/>, <see cref="LabelShadowStrategy"/>,
    /// <see cref="LabelResult"/> (<c>ComparisonResult*</c>); shadow lỗi không có bản ghi cũng đếm <see cref="ComparisonResultNotComparable"/> (P6-88).
    /// </summary>
    public const string ShadowComparisons = "tadss.shadow.comparisons";

    /// <summary>
    /// Histogram (không đơn vị): mức cọc SHADOW − PRIMARY khi cả hai là <c>APPROVED</c> và so được, nhãn <see cref="LabelPrimaryStrategy"/>,
    /// <see cref="LabelShadowStrategy"/>; biên ở <see cref="DepositRateDeltaBucketBoundaries"/> (P6-88).
    /// </summary>
    public const string ShadowDepositRateDelta = "tadss.shadow.deposit_rate_delta";

    /// <summary>Histogram (ms): thời gian xử lý mỗi request <c>/api/*</c>, nhãn <see cref="LabelEndpoint"/>, <see cref="LabelStatusCode"/>.</summary>
    public const string DecisionDuration = "tadss.decision.duration";

    /// <summary>Histogram (ms): thời gian pipeline strategy, nhãn <see cref="LabelStrategy"/>, <see cref="LabelOutcome"/> (<c>PipelineOutcome*</c>).</summary>
    public const string PipelineDuration = "tadss.pipeline.duration";

    /// <summary>Counter: số quyết định fallback, nhãn <see cref="LabelReason"/> (<c>FallbackReason*</c>), <see cref="LabelStrategy"/>.</summary>
    public const string Fallbacks = "tadss.fallbacks";

    /// <summary>Gauge: trạng thái circuit breaker của từng strategy (<see cref="CircuitStateValue"/>), nhãn <see cref="LabelStrategy"/>.</summary>
    public const string CircuitState = "tadss.circuit.state";

    /// <summary>Gauge: trạng thái circuit breaker của Redis (<see cref="CircuitStateValue"/>), không nhãn; chỉ phát khi dùng Redis.</summary>
    public const string CacheCircuitState = "tadss.cache.circuit.state";

    /// <summary>Gauge: số quyết định đang chờ duyệt, nhãn <see cref="LabelBranch"/>.</summary>
    public const string PendingApprovals = "tadss.pending_approvals";

    /// <summary>Counter: số override mới được ghi, nhãn <see cref="LabelAction"/>.</summary>
    public const string Overrides = "tadss.overrides";

    // ── Tên nhãn ─────────────────────────────────────────────────────────────────

    /// <summary>Nhãn <c>section</c>.</summary>
    public const string LabelSection = "section";

    /// <summary>Nhãn <c>strategy</c>.</summary>
    public const string LabelStrategy = "strategy";

    /// <summary>Nhãn <c>result</c>.</summary>
    public const string LabelResult = "result";

    /// <summary>Nhãn <c>reason</c>.</summary>
    public const string LabelReason = "reason";

    /// <summary>Nhãn <c>outcome</c>.</summary>
    public const string LabelOutcome = "outcome";

    /// <summary>Nhãn <c>status</c>.</summary>
    public const string LabelStatus = "status";

    /// <summary>Nhãn <c>execution_type</c>.</summary>
    public const string LabelExecutionType = "execution_type";

    /// <summary>Nhãn <c>endpoint</c>.</summary>
    public const string LabelEndpoint = "endpoint";

    /// <summary>Nhãn <c>status_code</c>.</summary>
    public const string LabelStatusCode = "status_code";

    /// <summary>Nhãn <c>branch</c>.</summary>
    public const string LabelBranch = "branch";

    /// <summary>Nhãn <c>action</c>.</summary>
    public const string LabelAction = "action";

    /// <summary>Nhãn <c>reason_code</c>.</summary>
    public const string LabelReasonCode = "reason_code";

    /// <summary>Nhãn <c>role</c> (vai bản ghi: <c>PRIMARY</c> / <c>SHADOW</c>).</summary>
    public const string LabelRole = "role";

    /// <summary>Nhãn <c>primary_strategy</c>.</summary>
    public const string LabelPrimaryStrategy = "primary_strategy";

    /// <summary>Nhãn <c>shadow_strategy</c>.</summary>
    public const string LabelShadowStrategy = "shadow_strategy";

    // ── Giá trị nhãn ─────────────────────────────────────────────────────────────

    /// <summary>Cache có kết quả.</summary>
    public const string CacheResultHit = "hit";

    /// <summary>Cache không có kết quả (hoặc cache lỗi).</summary>
    public const string CacheResultMiss = "miss";

    /// <summary>Bỏ qua Redis vì breaker đang mở.</summary>
    public const string CacheResultBypass = "bypass";

    /// <summary>Việc shadow đã ghi bản ghi <c>SHADOW</c>.</summary>
    public const string ShadowOutcomeRecorded = "recorded";

    /// <summary>Việc shadow thất bại, không có bản ghi.</summary>
    public const string ShadowOutcomeFailed = "failed";

    /// <summary>Lý do bỏ việc shadow: hàng đợi đầy.</summary>
    public const string ShadowDropReasonQueueFull = "queue_full";

    /// <summary>Pipeline trả kết quả của strategy.</summary>
    public const string PipelineOutcomeAutomated = "automated";

    /// <summary>Pipeline trả quyết định fallback.</summary>
    public const string PipelineOutcomeFallback = "fallback";

    /// <summary>Pipeline vượt outer timeout (<c>DecisionTimeoutException</c>).</summary>
    public const string PipelineOutcomeTimeout = "timeout";

    /// <summary>Fallback vì strategy vượt inner timeout.</summary>
    public const string FallbackReasonTimeout = "timeout";

    /// <summary>Fallback vì strategy ném lỗi.</summary>
    public const string FallbackReasonException = "exception";

    /// <summary>Fallback vì circuit breaker của strategy đang mở.</summary>
    public const string FallbackReasonCircuitOpen = "circuit_open";

    /// <summary>Shadow cùng trạng thái, cọc cao hơn bản chính.</summary>
    public const string ComparisonResultHigher = "higher";

    /// <summary>Shadow cùng trạng thái và cùng mức cọc (hoặc cùng trạng thái không có cọc).</summary>
    public const string ComparisonResultEqual = "equal";

    /// <summary>Shadow cùng trạng thái, cọc thấp hơn bản chính.</summary>
    public const string ComparisonResultLower = "lower";

    /// <summary>Shadow ra trạng thái khác bản chính (VD chính <c>APPROVED</c>, shadow <c>NEED_APPROVAL</c>).</summary>
    public const string ComparisonResultStatusChanged = "status_changed";

    /// <summary>Không so được: một trong hai bản là fallback (cọc 100 % do sự cố) hoặc shadow lỗi không có bản ghi.</summary>
    public const string ComparisonResultNotComparable = "not_comparable";

    /// <summary>Giá trị nhãn <see cref="LabelReasonCode"/> cho mọi mã lý do ngoài <see cref="KnownReasonCodes"/> (giữ số chuỗi nhãn hữu hạn).</summary>
    public const string ReasonCodeOther = "OTHER";

    /// <summary>
    /// Tập mã lý do hữu hạn được giữ nguyên trên nhãn <see cref="LabelReasonCode"/>: mã của SDK và mã riêng của các strategy đăng ký
    /// (Application không tham chiếu project strategy nên mã riêng viết literal; unit test đối chiếu với hằng của strategy).
    /// </summary>
    public static IReadOnlySet<string> KnownReasonCodes { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        ReasonCodes.TierDeposit,
        ReasonCodes.HighValueReview,
        ReasonCodes.NoShowHistoryReview,
        ReasonCodes.PeakHourDeposit,
        ReasonCodes.OffPeakDeposit,
        ReasonCodes.ApprovalWindowUnavailable,
        ReasonCodes.FallbackStrategyTimeout,
        ReasonCodes.FallbackStrategyException,
        ReasonCodes.FallbackCircuitOpen,
        "REPEATED_PAYMENT_EXPIRY",
        "RISK_ADJUSTED_DEPOSIT",
    };

    /// <summary>Đuôi nhãn <c>endpoint</c> khi request bị từ chối trước routing (401/413/429): <c>"{METHOD} unmatched"</c>.</summary>
    public const string EndpointUnmatched = "unmatched";

    /// <summary>
    /// Tên mọi instrument của meter; dùng để đối chiếu dashboard (OB-1) và kiểm tra tập metric thực sự được phát.
    /// </summary>
    public static IReadOnlyList<string> AllInstrumentNames { get; } =
    [
        ConfigReloadFailures,
        StrategyAbandoned,
        CacheRequests,
        ShadowDropped,
        ShadowExecutions,
        Decisions,
        DecisionDuration,
        PipelineDuration,
        Fallbacks,
        CircuitState,
        CacheCircuitState,
        PendingApprovals,
        Overrides,
        DecisionDepositRate,
        ShadowComparisons,
        ShadowDepositRateDelta,
    ];

    /// <summary>
    /// Biên bucket (ms) của mọi histogram thời gian. Có 150, 500 và 700 trùng ngưỡng KPI (SC1, SC2) nên "tỉ lệ request ≤ ngưỡng"
    /// là phép đếm chính xác trên bucket, không phải nội suy phân vị.
    /// </summary>
    public static IReadOnlyList<double> DurationBucketBoundariesMs { get; } =
        [5, 10, 25, 50, 75, 100, 150, 200, 300, 500, 700, 1000, 2500, 5000];

    /// <summary>Biên bucket của <see cref="DecisionDepositRate"/>: bước 0,1 trên 0–1 (bucket cuối 1,0 là cọc 100 %).</summary>
    public static IReadOnlyList<double> DepositRateBucketBoundaries { get; } =
        [0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9, 1.0];

    /// <summary>Biên bucket của <see cref="ShadowDepositRateDelta"/>: đối xứng quanh 0, mịn gần 0 để thấy lệch nhỏ.</summary>
    public static IReadOnlyList<double> DepositRateDeltaBucketBoundaries { get; } =
        [-0.5, -0.3, -0.2, -0.1, -0.05, -0.01, 0, 0.01, 0.05, 0.1, 0.2, 0.3, 0.5];
}
