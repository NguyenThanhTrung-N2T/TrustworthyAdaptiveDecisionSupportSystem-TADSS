using System.Text.Json.Serialization;
using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.Enums;

namespace Shared.DecisionContractSDK.DTOs.Decisions;

/// <summary>Một sự kiện có ngày trong <c>customer.history.events</c> (INTEGRATION_SPEC §3.3).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CustomerHistoryEventDto
{
    /// <summary>Loại sự kiện; mỗi loại ứng với một bộ đếm của lịch sử.</summary>
    public required CustomerHistoryEventType Type { get; init; }

    /// <summary>Thời điểm xảy ra (có offset), phải trước <c>requestedAt</c>.</summary>
    [JsonConverter(typeof(OffsetDateTimeConverter))]
    public required DateTimeOffset OccurredAt { get; init; }
}
