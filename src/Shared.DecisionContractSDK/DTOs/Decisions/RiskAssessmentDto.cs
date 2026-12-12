using System.Text.Json.Serialization;
using Shared.DecisionContractSDK.Common;

namespace Shared.DecisionContractSDK.DTOs.Decisions;

/// <summary>
/// Giải thích mức cọc do strategy tính theo rủi ro của khách (INTEGRATION_SPEC §3.3). Chỉ có khi quyết định là <c>APPROVED</c>
/// và strategy cung cấp; mọi trường luôn xuất hiện trên wire.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class RiskAssessmentDto
{
    /// <summary>Tỷ lệ cọc nền (khi không nâng) trong <c>[0, 1]</c>.</summary>
    public required decimal BaseDepositRate { get; init; }

    /// <summary>Điểm rủi ro trong <c>[0, 1]</c>.</summary>
    public required decimal RiskScore { get; init; }

    /// <summary>Số lần thiệt hại được tính.</summary>
    public required int AdverseCount { get; init; }

    /// <summary>Số đơn đã kết thúc được tính.</summary>
    public required int SettledCount { get; init; }

    /// <summary>Thời điểm thiệt hại gần nhất (có offset) hoặc <c>null</c>.</summary>
    [JsonConverter(typeof(OffsetDateTimeConverter))]
    public required DateTimeOffset? LastAdverseAt { get; init; }

    /// <summary>Số lần hoàn tất thêm để cọc về mức nền (0..50); <c>null</c> khi cần nhiều hơn 50.</summary>
    public required int? CompletionsToBaseRate { get; init; }
}
