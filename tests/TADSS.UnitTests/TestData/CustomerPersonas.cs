using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;

namespace TADSS.UnitTests.TestData;

/// <summary>
/// Chân dung khách P0…P10 của plan 6D-C Mục 6.1 (lịch sử <c>n</c> lần đặt, <c>k</c> lần thiệt hại), dùng chung cho test định tuyến <c>HasAdverseHistory</c>,
/// test strategy <c>RiskAdjusted</c> và IT-17. Chỉ chứa phần dữ liệu khách (bộ đếm, hạng; P9 thêm sự kiện có ngày); số kỳ vọng về cọc nằm ở file vector của strategy, không ở đây.
/// <see cref="RoutedToRiskAdjusted"/> là kỳ vọng định tuyến với bộ đếm mặc định (<c>NoShow</c> + <c>LateCancelled</c>).
/// </summary>
internal static class CustomerPersonas
{
    /// <summary>Các chân dung cố định (P7 lấy <c>c</c> = 2; các mốc khác dùng <see cref="P7"/>).</summary>
    public static IReadOnlyList<(string Code, CustomerProfile Customer, bool RoutedToRiskAdjusted)> All { get; } =
    [
        ("P0", P0(), false),
        ("P1", P1(), true),
        ("P2", P2(), true),
        ("P3", P3(), true),
        ("P4", P4(), false),
        ("P5", P5(), true),
        ("P6", P6(), false),
        ("P7", P7(cleanVisits: 2), true),
        ("P8", P8(), true),
        ("P9", P9(), true),
        ("P10", P10(), true),
    ];

    /// <summary>Khách mới, chưa đặt lần nào (0, 0).</summary>
    public static CustomerProfile P0() => Member(CustomerTier.STANDARD, completed: 0);

    /// <summary>Lần đầu đặt online đã không đến (1, 1).</summary>
    public static CustomerProfile P1() => Member(CustomerTier.STANDARD, completed: 0, noShow: 1);

    /// <summary>Khách quen 30 lần chơi đủ, lỡ 1 lần không đến (31, 1).</summary>
    public static CustomerProfile P2() => Member(CustomerTier.STANDARD, completed: 30, noShow: 1);

    /// <summary>Hay hủy sát giờ: 4 lần hủy muộn, 6 lần chơi đủ (10, 4).</summary>
    public static CustomerProfile P3() => Member(CustomerTier.STANDARD, completed: 6, lateCancelled: 4);

    /// <summary>Nhiều lần giữ chỗ không trả tiền: 4 lần hết hạn (dưới ngưỡng từ chối 5), 3 lần chơi đủ (3, 0).</summary>
    public static CustomerProfile P4() => Member(CustomerTier.STANDARD, completed: 3, paymentExpired: 4);

    /// <summary>Khách GOLD, 1 lần không đến, 5 lần chơi đủ (6, 1).</summary>
    public static CustomerProfile P5() => Member(CustomerTier.GOLD, completed: 5, noShow: 1);

    /// <summary>Chỉ hủy sớm (hoàn 100 %, 3 lần), 2 lần chơi đủ (5, 0): hủy sớm không là thiệt hại.</summary>
    public static CustomerProfile P6() => Member(CustomerTier.STANDARD, completed: 2, cancelled: 3);

    /// <summary>Khách đang "sửa mình": 1 lần không đến, rồi chơi đủ thêm <paramref name="cleanVisits"/> lần (1 + c, 1).</summary>
    public static CustomerProfile P7(int cleanVisits) => Member(CustomerTier.STANDARD, completed: cleanVisits, noShow: 1);

    /// <summary>2 lần không đến (2, 2).</summary>
    public static CustomerProfile P8() => Member(CustomerTier.STANDARD, completed: 0, noShow: 2);

    /// <summary>Tuổi (ngày) lần không đến của P9: thiệt hại nhẹ đi nhưng vẫn bị nâng.</summary>
    public const int P9NoShowAgeDays = 400;

    /// <summary>Tuổi (ngày) lần không đến của biến thể P9b: đủ cũ để về mức nền.</summary>
    public const int P9bNoShowAgeDays = 1000;

    /// <summary>
    /// Như P1 nhưng lần không đến là sự kiện có ngày (contract v3 <c>history.events</c>) cách <see cref="DomainTestData.RequestedAt"/>
    /// <paramref name="noShowAgeDays"/> ngày (mặc định 400; P9b dùng <see cref="P9bNoShowAgeDays"/>). Bộ đếm vẫn (1, 1).
    /// </summary>
    /// <param name="noShowAgeDays">Số ngày từ lần không đến tới lúc gửi yêu cầu.</param>
    public static CustomerProfile P9(int noShowAgeDays = P9NoShowAgeDays) =>
        DomainTestData.CreateMember(
            CustomerTier.STANDARD,
            new CustomerHistory(
                completedCount: 0,
                noShowCount: 1,
                cancelledCount: 0,
                lateCancelledCount: 0,
                paymentExpiredCount: 0,
                lastCompletedAt: null,
                events: [new CustomerHistoryEvent(CustomerHistoryEventType.NO_SHOW, DomainTestData.RequestedAt.AddDays(-noShowAgeDays))]));

    /// <summary>Như P1, đặt đơn lớn (phần đơn lớn thuộc reservation, không thuộc hồ sơ khách).</summary>
    public static CustomerProfile P10() => Member(CustomerTier.STANDARD, completed: 0, noShow: 1);

    private static CustomerProfile Member(
        CustomerTier tier,
        int completed,
        int noShow = 0,
        int cancelled = 0,
        int lateCancelled = 0,
        int paymentExpired = 0) =>
        DomainTestData.CreateMember(
            tier,
            new CustomerHistory(
                completedCount: completed,
                noShowCount: noShow,
                cancelledCount: cancelled,
                lateCancelledCount: lateCancelled,
                paymentExpiredCount: paymentExpired,
                lastCompletedAt: null));
}
