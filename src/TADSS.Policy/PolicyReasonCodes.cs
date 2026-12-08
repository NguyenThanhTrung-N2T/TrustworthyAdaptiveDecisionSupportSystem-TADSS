using Shared.DecisionContractSDK.Common;

namespace TADSS.Policy;

/// <summary>Mã lý do riêng của bộ máy chính sách và tập mã lý do file chính sách được dùng sẵn.</summary>
public static class PolicyReasonCodes
{
    /// <summary>Request khác tiền tệ của chính sách: cọc 100 % (điều chỉnh R6, không ném lỗi).</summary>
    public const string PolicyNotApplicable = "POLICY_NOT_APPLICABLE";

    /// <summary>Khách nhiều lần giữ chỗ hết hạn thanh toán (cùng mã với <c>DefaultDecisionStrategy</c>).</summary>
    public const string RepeatedPaymentExpiry = "REPEATED_PAYMENT_EXPIRY";

    /// <summary>
    /// Mã lý do mọi file chính sách được dùng: mã nghiệp vụ của SDK và hai mã trên. Không gồm mã do runtime tự gán
    /// (fallback, hết cửa sổ duyệt) để chính sách không giả dạng sự cố.
    /// </summary>
    public static IReadOnlySet<string> BuiltIn { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        ReasonCodes.TierDeposit,
        ReasonCodes.HighValueReview,
        ReasonCodes.NoShowHistoryReview,
        ReasonCodes.PeakHourDeposit,
        ReasonCodes.OffPeakDeposit,
        RepeatedPaymentExpiry,
        PolicyNotApplicable
    };
}
