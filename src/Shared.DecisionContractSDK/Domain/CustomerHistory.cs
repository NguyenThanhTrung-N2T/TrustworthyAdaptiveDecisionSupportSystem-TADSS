using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;

namespace Shared.DecisionContractSDK.Domain;

/// <summary>
/// Lịch sử đặt chỗ của khách, do client tính từ các booking đã kết thúc (INTEGRATION_SPEC §3.3). Có thêm danh sách
/// sự kiện có ngày (<see cref="Events"/>, mới nhất trước, tối đa <see cref="MaxEvents"/>); rỗng khi client không gửi.
/// </summary>
public sealed class CustomerHistory
{
    /// <summary>Số sự kiện có ngày tối đa của một lịch sử.</summary>
    public const int MaxEvents = 20;

    /// <summary>Số booking đã hoàn tất.</summary>
    public int CompletedCount { get; }

    /// <summary>Số lần không đến.</summary>
    public int NoShowCount { get; }

    /// <summary>Số lần khách tự hủy và được hoàn đủ theo chính sách hủy.</summary>
    public int CancelledCount { get; }

    /// <summary>Số lần khách tự hủy nhưng không được hoàn đủ (hủy muộn).</summary>
    public int LateCancelledCount { get; }

    /// <summary>Số booking bị hệ thống hủy do hết hạn thanh toán.</summary>
    public int PaymentExpiredCount { get; }

    /// <summary>Thời điểm hoàn tất gần nhất (nếu có).</summary>
    public DateTimeOffset? LastCompletedAt { get; }

    /// <summary>
    /// Các sự kiện có ngày gần nhất, mới nhất trước (thời điểm không tăng; hai sự kiện cùng thời điểm được phép); số sự kiện mỗi loại
    /// không vượt bộ đếm cùng loại. Rỗng khi client không gửi (request kiểu cũ không có <c>events</c>).
    /// </summary>
    public IReadOnlyList<CustomerHistoryEvent> Events { get; }

    /// <summary>Khởi tạo lịch sử khách không có sự kiện có ngày; mọi số đếm không âm.</summary>
    /// <param name="completedCount">Số booking đã hoàn tất.</param>
    /// <param name="noShowCount">Số lần không đến.</param>
    /// <param name="cancelledCount">Số lần tự hủy được hoàn đủ.</param>
    /// <param name="lateCancelledCount">Số lần hủy muộn.</param>
    /// <param name="paymentExpiredCount">Số lần hết hạn thanh toán.</param>
    /// <param name="lastCompletedAt">Thời điểm hoàn tất gần nhất.</param>
    /// <exception cref="DomainInvariantException">Khi có số đếm âm.</exception>
    public CustomerHistory(
        int completedCount,
        int noShowCount,
        int cancelledCount,
        int lateCancelledCount,
        int paymentExpiredCount,
        DateTimeOffset? lastCompletedAt)
        : this(completedCount, noShowCount, cancelledCount, lateCancelledCount, paymentExpiredCount, lastCompletedAt, [])
    {
    }

    /// <summary>Khởi tạo lịch sử khách kèm sự kiện có ngày và kiểm tra bất biến.</summary>
    /// <param name="completedCount">Số booking đã hoàn tất.</param>
    /// <param name="noShowCount">Số lần không đến.</param>
    /// <param name="cancelledCount">Số lần tự hủy được hoàn đủ.</param>
    /// <param name="lateCancelledCount">Số lần hủy muộn.</param>
    /// <param name="paymentExpiredCount">Số lần hết hạn thanh toán.</param>
    /// <param name="lastCompletedAt">Thời điểm hoàn tất gần nhất.</param>
    /// <param name="events">0..<see cref="MaxEvents"/> sự kiện, mới nhất trước, không có phần tử null, mỗi loại không vượt bộ đếm cùng loại.</param>
    /// <exception cref="DomainInvariantException">Khi có số đếm âm hoặc danh sách sự kiện vi phạm bất biến.</exception>
    public CustomerHistory(
        int completedCount,
        int noShowCount,
        int cancelledCount,
        int lateCancelledCount,
        int paymentExpiredCount,
        DateTimeOffset? lastCompletedAt,
        IReadOnlyList<CustomerHistoryEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);

        if (completedCount < 0 || noShowCount < 0 || cancelledCount < 0 || lateCancelledCount < 0 || paymentExpiredCount < 0)
        {
            throw new DomainInvariantException(
                "INVALID_CUSTOMER_HISTORY",
                "History counts must be greater than or equal to 0.",
                nameof(CustomerHistory));
        }

        CompletedCount = completedCount;
        NoShowCount = noShowCount;
        CancelledCount = cancelledCount;
        LateCancelledCount = lateCancelledCount;
        PaymentExpiredCount = paymentExpiredCount;
        LastCompletedAt = lastCompletedAt;

        EnsureValidEvents(events);
        Events = Array.AsReadOnly(events.ToArray());
    }

    /// <summary>Bộ đếm ứng với một loại sự kiện.</summary>
    /// <param name="type">Loại sự kiện.</param>
    /// <exception cref="ArgumentOutOfRangeException">Khi <paramref name="type"/> không được định nghĩa.</exception>
    public int CountOf(CustomerHistoryEventType type) =>
        CountFor(type, CompletedCount, NoShowCount, CancelledCount, LateCancelledCount, PaymentExpiredCount);

    /// <summary>
    /// Bảng loại sự kiện ↔ bộ đếm duy nhất của SDK, dùng chung cho <see cref="CountOf"/> và ánh xạ wire (kiểm trước khi dựng domain).
    /// </summary>
    internal static int CountFor(
        CustomerHistoryEventType type,
        int completedCount,
        int noShowCount,
        int cancelledCount,
        int lateCancelledCount,
        int paymentExpiredCount) => type switch
    {
        CustomerHistoryEventType.COMPLETED => completedCount,
        CustomerHistoryEventType.NO_SHOW => noShowCount,
        CustomerHistoryEventType.LATE_CANCELLED => lateCancelledCount,
        CustomerHistoryEventType.CANCELLED => cancelledCount,
        CustomerHistoryEventType.PAYMENT_EXPIRED => paymentExpiredCount,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "History event type is not defined.")
    };

    private void EnsureValidEvents(IReadOnlyList<CustomerHistoryEvent> events)
    {
        if (events.Count > MaxEvents || events.Any(item => item is null))
        {
            throw new DomainInvariantException(
                "INVALID_HISTORY_EVENTS", $"Events must contain 0..{MaxEvents} non-null elements.", nameof(Events));
        }

        for (var i = 1; i < events.Count; i++)
        {
            if (events[i].OccurredAt > events[i - 1].OccurredAt)
            {
                throw new DomainInvariantException("INVALID_HISTORY_EVENTS", "Events must be ordered newest first.", nameof(Events));
            }
        }

        foreach (var group in events.GroupBy(item => item.Type))
        {
            if (group.Count() > CountOf(group.Key))
            {
                throw new DomainInvariantException(
                    "INVALID_HISTORY_EVENTS",
                    $"Number of {group.Key} events ({group.Count()}) exceeds the matching history count ({CountOf(group.Key)}).",
                    nameof(Events));
            }
        }
    }
}
