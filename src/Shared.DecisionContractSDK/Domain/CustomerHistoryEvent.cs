using Shared.DecisionContractSDK.Enums;

namespace Shared.DecisionContractSDK.Domain;

/// <summary>
/// Một sự kiện có ngày trong lịch sử của khách (contract v3): loại sự kiện và thời điểm xảy ra (có offset, so sánh theo instant).
/// </summary>
public sealed class CustomerHistoryEvent
{
    /// <summary>Loại sự kiện.</summary>
    public CustomerHistoryEventType Type { get; }

    /// <summary>Thời điểm xảy ra: giờ kết thúc chơi với <c>COMPLETED</c>/<c>NO_SHOW</c>, thời điểm hủy với ba loại hủy.</summary>
    public DateTimeOffset OccurredAt { get; }

    /// <summary>Khởi tạo sự kiện và kiểm tra bất biến.</summary>
    /// <param name="type">Loại sự kiện (phải là thành viên đã định nghĩa).</param>
    /// <param name="occurredAt">Thời điểm xảy ra.</param>
    /// <exception cref="DomainInvariantException">Khi <paramref name="type"/> không được định nghĩa.</exception>
    public CustomerHistoryEvent(CustomerHistoryEventType type, DateTimeOffset occurredAt)
    {
        if (!Enum.IsDefined(type))
        {
            throw new DomainInvariantException("INVALID_HISTORY_EVENTS", $"History event type '{type}' is not defined.", nameof(Type));
        }

        Type = type;
        OccurredAt = occurredAt;
    }
}
