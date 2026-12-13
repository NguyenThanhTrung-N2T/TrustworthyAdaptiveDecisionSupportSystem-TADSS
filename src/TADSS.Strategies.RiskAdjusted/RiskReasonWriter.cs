using System.Globalization;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;

namespace TADSS.Strategies.RiskAdjusted;

/// <summary>
/// Soạn các dòng <c>reasons</c> của <see cref="RiskAdjustedDecisionStrategy"/> khi đã tính hồ sơ rủi ro: bảng đã dùng (id + SHA-256),
/// số liệu của khách, lần thiệt hại gần nhất và số thiệt hại sau suy giảm (khi request có sự kiện có ngày), mức nền và mức mới, các dòng
/// "còn bao nhiêu lần nữa" và lần đến chơi gần nhất (chỉ để đọc, không vào công thức).
/// </summary>
internal static class RiskReasonWriter
{
    /// <summary>Số liệu của một lần tính hồ sơ rủi ro.</summary>
    internal sealed record Assessment(
        int LeadTimeCellIndex,
        long Settled,
        long Adverse,
        decimal AdverseWeight,
        int HalfLifeDays,
        decimal CustomerProbability,
        decimal BaseRate,
        decimal RiskRate,
        decimal Rate,
        int? CompletionsToBaseRate,
        decimal MinimumRiskRate);

    /// <summary>Các dòng lý do của hồ sơ rủi ro (nối sau lý do của quyết định nền).</summary>
    internal static IReadOnlyList<string> Write(
        RiskTable table,
        Assessment assessment,
        Reservation reservation,
        CustomerHistory history,
        int noShowReviewThreshold,
        int paymentExpiryRejectThreshold)
    {
        var raised = assessment.Rate > assessment.BaseRate;
        var lines = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture,
                $"Hồ sơ rủi ro theo bảng {table.Id} (SHA-256 {table.ContentSha256}): {assessment.Adverse} lần thiệt hại ({string.Join(" + ", table.LossCounters)}) " +
                $"trên {assessment.Settled} đơn đã kết thúc, ô đặt trước {RiskTable.LeadTimeCellNames[assessment.LeadTimeCellIndex]}, " +
                $"p̂ = {assessment.CustomerProbability.ToString("0.0000", CultureInfo.InvariantCulture)}.")
        };

        // Contract v3: có sự kiện có ngày thì ghi lần thiệt hại gần nhất và k sau suy giảm (không có sự kiện ⇒ reasons như trước T26)
        if (history.Events.Count > 0)
        {
            lines.AddRange(TimeLines(table, assessment, reservation.RequestedAt, history.Events));
        }

        lines.Add(
            raised
                ? $"Nâng cọc theo rủi ro: mức nền {FormatPercent(assessment.BaseRate)} -> mức mới {FormatPercent(assessment.Rate)}."
                : $"Giữ mức cọc nền {FormatPercent(assessment.BaseRate)}: mức theo rủi ro {FormatPercent(RiskScorer.RoundRate(assessment.RiskRate))} không cao hơn.");

        if (raised)
        {
            lines.Add(ZLine(assessment));
        }

        // Ngưỡng của strategy nền: chạm ngưỡng thì nền đã trả NEED_APPROVAL / REJECTED và strategy không tới bước này, nên số còn lại thường ≥ 1
        var noShowRemaining = noShowReviewThreshold - history.NoShowCount;
        if (noShowRemaining > 0)
        {
            lines.Add($"Còn {noShowRemaining} lần không đến nữa thì đơn sau phải chờ quản lý duyệt (ngưỡng {noShowReviewThreshold}).");
        }

        // Nền từ chối khi số lần hết hạn thanh toán ≥ ngưỡng VÀ nhiều hơn số lần hoàn tất, nên mốc thật là max(ngưỡng, hoàn tất + 1)
        if (paymentExpiryRejectThreshold > 0)
        {
            var rejectAt = Math.Max((long)paymentExpiryRejectThreshold, (long)history.CompletedCount + 1);
            var expiryRemaining = rejectAt - history.PaymentExpiredCount;
            if (expiryRemaining > 0)
            {
                lines.Add($"Còn {expiryRemaining} lần giữ chỗ mà không thanh toán nữa thì đơn sau bị từ chối " +
                    $"(ngưỡng {paymentExpiryRejectThreshold} lần và nhiều hơn số lần hoàn tất).");
            }
        }

        if (history.LastCompletedAt is { } lastCompletedAt)
        {
            var local = reservation.ToBranchLocal(lastCompletedAt).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);
            lines.Add($"Lần đến chơi đầy đủ gần nhất: {local} (giờ chi nhánh).");
        }

        return lines;
    }

    // Lần thiệt hại gần nhất trong danh sách (hoặc mốc sự kiện cũ nhất khi mọi thiệt hại nằm ngoài danh sách), số lần chơi đủ từ đó, k sau suy giảm
    private static IEnumerable<string> TimeLines(RiskTable table, Assessment assessment, DateTimeOffset requestedAt, IReadOnlyList<CustomerHistoryEvent> events)
    {
        var newest = events.Select((item, index) => (item, index)).FirstOrDefault(pair => table.IsLoss(pair.item.Type));
        if (newest.item is { } adverse)
        {
            var completed = events.Take(newest.index).Count(item => item.Type == CustomerHistoryEventType.COMPLETED);
            yield return $"Lần {Label(adverse.Type)} gần nhất cách đây {Days(RiskTable.AgeTicks(requestedAt, adverse))}; từ đó đã đến chơi đầy đủ {completed} lần.";
        }
        else
        {
            var completed = events.Count(item => item.Type == CustomerHistoryEventType.COMPLETED);
            yield return $"Lần thiệt hại gần nhất cũ hơn sự kiện cũ nhất được gửi (cách đây {Days(RiskTable.AgeTicks(requestedAt, events[^1]))}); " +
                $"từ đó đã đến chơi đầy đủ ít nhất {completed} lần.";
        }

        var weight = RiskScorer.RoundRiskScore(assessment.AdverseWeight).ToString("0.0000", CultureInfo.InvariantCulture);
        yield return $"Thiệt hại nhẹ dần theo thời gian (nửa đời {assessment.HalfLifeDays} ngày): {assessment.Adverse} lần thiệt hại tính như {weight} lần.";
    }

    // Số ngày nguyên (sàn) của tuổi; dưới một ngày thì không ghi "0 ngày"
    private static string Days(long ageTicks)
    {
        var days = ageTicks / TimeSpan.TicksPerDay;
        return days == 0 ? "dưới 1 ngày" : $"{days} ngày";
    }

    private static string Label(CustomerHistoryEventType type) => type switch
    {
        CustomerHistoryEventType.NO_SHOW => "không đến",
        CustomerHistoryEventType.LATE_CANCELLED => "hủy muộn",
        CustomerHistoryEventType.CANCELLED => "hủy",
        CustomerHistoryEventType.PAYMENT_EXPIRED => "hết hạn thanh toán",
        _ => "đến chơi",
    };

    // Nền thấp hơn RLo: khách đã có thiệt hại thì r_risk ≥ RLo > nền với mọi n, nên đến chơi thêm bao nhiêu lần cũng không về nền
    // (Z vẫn là null như "hơn 50 lần" trên wire; chỉ câu chữ phân biệt "xa" với "không bao giờ")
    private static string ZLine(Assessment assessment) => assessment switch
    {
        { CompletionsToBaseRate: { } completions } =>
            $"Đến chơi đầy đủ thêm {completions} lần nữa thì cọc về mức nền {FormatPercent(assessment.BaseRate)}.",
        _ when assessment.BaseRate < assessment.MinimumRiskRate =>
            $"Khách đã có lần thiệt hại nên cọc thấp nhất là {FormatPercent(assessment.MinimumRiskRate)}, " +
            $"đến chơi đầy đủ thêm bao nhiêu lần cũng không về mức nền {FormatPercent(assessment.BaseRate)}.",
        _ => $"Cần đến chơi đầy đủ thêm hơn {RiskAssessment.MaxCompletionsToBaseRate} lần nữa thì cọc mới về mức nền {FormatPercent(assessment.BaseRate)}.",
    };

    private static string FormatPercent(decimal rate) => (rate * 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%";
}
