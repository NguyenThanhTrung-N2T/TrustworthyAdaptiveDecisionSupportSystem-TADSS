using System.Globalization;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using TADSS.Strategies.Default;
using TADSS.UnitTests.Strategies;

namespace TADSS.UnitTests.TestData;

/// <summary>
/// Lưới đầu vào đại diện của chính sách cọc Default (khách vãng lai + 5 hạng × giờ bắt đầu ở biên cao điểm ngày thường / cuối tuần ×
/// số lần không đến × (bỏ thanh toán, đã chơi) × giá trị đơn) và các bộ tham số được kiểm. Dùng chung cho
/// <see cref="DefaultDecisionPolicyPropertyTests"/> (tính chất của 2.2.0) và test tương đương với file chính sách (UT-16).
/// </summary>
internal static class DefaultPolicyGrid
{
    public static readonly string[] Starts =
    [
        "2026-11-20T10:00:00+07:00", "2026-11-20T16:59:00+07:00", "2026-11-20T17:00:00+07:00", "2026-11-20T20:59:00+07:00",
        "2026-11-20T21:00:00+07:00", "2026-11-21T07:59:00+07:00", "2026-11-21T08:00:00+07:00", "2026-11-21T20:59:00+07:00",
        "2026-11-22T12:00:00+07:00", "2026-11-22T21:00:00+07:00",
    ];

    public static readonly CustomerTier?[] Customers =
        [null, CustomerTier.STANDARD, CustomerTier.SILVER, CustomerTier.GOLD, CustomerTier.PLATINUM, CustomerTier.DIAMOND];

    public static readonly int[] NoShows = [0, 1, 2, 3];

    public static readonly (int Expired, int Completed)[] PaymentHistories =
        [(0, 12), (1, 12), (4, 12), (5, 12), (6, 12), (0, 0), (4, 0), (5, 0), (6, 0)];

    public static readonly decimal[] Prices = [0m, 228_000m, 1_999_999m, 2_000_000m, 2_000_001m];

    /// <summary>
    /// Bộ tham số theo tên: <c>deploy</c> (bản deploy, P6-59), <c>alternative</c> (chỉ STANDARD, 40 %, nới ngưỡng lịch sử lên 1),
    /// <c>code-default</c> (mặc định trong mã, giảm cọc tắt), <c>no-reject</c> (tắt cổng từ chối, đổi ngưỡng và tỷ lệ theo hạng).
    /// </summary>
    public static DefaultStrategyOptions OptionsFor(string configuration, bool enabled = true) => configuration switch
    {
        "deploy" => DefaultDecisionStrategyOffPeakDiscountTests.DeployOptions(enabled),
        "alternative" => new DefaultStrategyOptions
        {
            OffPeakDiscountEnabled = enabled,
            OffPeakDiscountRate = 0.4m,
            OffPeakDiscountTiers = [CustomerTier.STANDARD],
            OffPeakDiscountMaxNoShowCount = 1,
            OffPeakDiscountMaxPaymentExpiredCount = 1,
        },
        "code-default" => new DefaultStrategyOptions(),
        "no-reject" => new DefaultStrategyOptions
        {
            PaymentExpiryRejectThreshold = 0,
            HighValueThreshold = 1_999_999m,
            NoShowReviewThreshold = 3,
            StandardDepositRate = 0.6m,
            SilverDepositRate = 0.45m,
            GoldDepositRate = 0.35m,
            PremiumDepositRate = 0.1234m,
            OffPeakDiscountEnabled = enabled,
            OffPeakDiscountRate = 0.25m,
            OffPeakDiscountTiers = [CustomerTier.STANDARD, CustomerTier.SILVER, CustomerTier.GOLD],
            OffPeakDiscountMaxNoShowCount = 2,
        },
        _ => throw new ArgumentOutOfRangeException(nameof(configuration), configuration, "Bộ tham số không có.")
    };

    /// <summary>Dựng reservation của một ô lưới; <paramref name="withHistory"/> = false thì khách không gửi lịch sử.</summary>
    public static Reservation Build(CustomerTier? tier, string start, int noShow, int expired, int completed, decimal price, bool withHistory = true)
    {
        var history = withHistory
            ? DomainTestData.CreateHistory(noShowCount: noShow, completedCount: completed, paymentExpiredCount: expired)
            : null;
        var customer = tier is { } member ? DomainTestData.CreateMember(member, history) : DomainTestData.CreateGuest(history);
        var item = DomainTestData.CreateItem(DateTimeOffset.Parse(start, CultureInfo.InvariantCulture));
        return DomainTestData.CreateReservation(items: [item], customer: customer, totalPrice: price);
    }

    /// <summary>
    /// Mọi ô lưới; kèm thêm các ô khách không gửi lịch sử (mỗi hạng × giờ × giá một lần) khi <paramref name="includeMissingHistory"/>.
    /// </summary>
    public static IEnumerable<Reservation> All(bool includeMissingHistory)
    {
        foreach (var tier in Customers)
        foreach (var start in Starts)
        {
            foreach (var noShow in NoShows)
            foreach (var (expired, completed) in PaymentHistories)
            foreach (var price in Prices)
            {
                yield return Build(tier, start, noShow, expired, completed, price);
            }

            if (includeMissingHistory)
            {
                foreach (var price in Prices)
                {
                    yield return Build(tier, start, 0, 0, 0, price, withHistory: false);
                }
            }
        }
    }
}
