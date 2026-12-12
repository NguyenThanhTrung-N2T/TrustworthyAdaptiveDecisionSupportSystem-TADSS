using System.Text.Json.Serialization;
using Shared.DecisionContractSDK.Common;

namespace Shared.DecisionContractSDK.Enums;

/// <summary>
/// Loại một sự kiện trong lịch sử có ngày của khách (contract v3, <c>history.events</c>); mỗi loại ứng với một bộ đếm của lịch sử.
/// Trên wire là chuỗi đúng tên thành viên; số, chuỗi số và chữ thường bị từ chối.
/// </summary>
[JsonConverter(typeof(StrictEnumConverterFactory))]
public enum CustomerHistoryEventType
{
    /// <summary>Booking đã hoàn tất (thời điểm là giờ kết thúc chơi); ứng với <c>completedCount</c>.</summary>
    COMPLETED = 0,

    /// <summary>Khách không đến (thời điểm là giờ kết thúc chơi); ứng với <c>noShowCount</c>.</summary>
    NO_SHOW = 1,

    /// <summary>Khách tự hủy muộn, không được hoàn đủ (thời điểm hủy); ứng với <c>lateCancelledCount</c>.</summary>
    LATE_CANCELLED = 2,

    /// <summary>Khách tự hủy và được hoàn đủ (thời điểm hủy); ứng với <c>cancelledCount</c>.</summary>
    CANCELLED = 3,

    /// <summary>Hệ thống hủy do hết hạn thanh toán (thời điểm hủy); ứng với <c>paymentExpiredCount</c>.</summary>
    PAYMENT_EXPIRED = 4
}
