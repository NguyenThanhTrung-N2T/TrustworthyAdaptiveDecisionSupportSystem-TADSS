using System.Globalization;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;

namespace TADSS.Policy.Facts;

/// <summary>
/// Giá trị của mọi trường trong <see cref="FieldCatalog"/> cho một request, tính một lần trước khi đánh giá điều kiện.
/// Bộ đếm lịch sử là 0 khi request không gửi lịch sử (giống <c>DefaultDecisionStrategy</c>); trường <c>demand.*</c> và
/// <c>metadata.*</c> thiếu dữ liệu thì null, mọi phép so sánh với null là sai.
/// </summary>
public sealed class PolicyFacts
{
    private static readonly IReadOnlyDictionary<string, FieldType> NoMetadataKeys =
        new Dictionary<string, FieldType>(StringComparer.Ordinal);

    private readonly Dictionary<string, FieldValue> _values;

    private PolicyFacts(Dictionary<string, FieldValue> values)
    {
        _values = values;
    }

    /// <summary>Tính các trường cố định (không có trường metadata nào được khai báo).</summary>
    /// <param name="reservation">Reservation của request.</param>
    /// <param name="context">Ngữ cảnh đánh giá (lịch cao điểm).</param>
    public static PolicyFacts From(Reservation reservation, DecisionContext context) =>
        From(reservation, context, NoMetadataKeys);

    /// <summary>Tính các trường cố định và các trường metadata được khai báo.</summary>
    /// <param name="reservation">Reservation của request.</param>
    /// <param name="context">Ngữ cảnh đánh giá (lịch cao điểm).</param>
    /// <param name="metadataKeys">Khóa metadata được khai báo và kiểu; số không đọc được theo văn hóa bất biến thì coi như thiếu.</param>
    public static PolicyFacts From(
        Reservation reservation,
        DecisionContext context,
        IReadOnlyDictionary<string, FieldType> metadataKeys)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(metadataKeys);

        var customer = reservation.Customer;
        var history = customer.History;
        var localStart = reservation.ToBranchLocal(reservation.EarliestStart);
        var latestEnd = reservation.Items.Max(item => item.End);
        var demand = reservation.Demand;

        var values = new Dictionary<string, FieldValue>(StringComparer.Ordinal)
        {
            [FieldCatalog.TotalPrice] = FieldValue.Of(reservation.TotalPrice),
            [FieldCatalog.Currency] = FieldValue.Of(reservation.Currency),
            [FieldCatalog.Channel] = FieldValue.Of(reservation.Channel.ToString()),
            [FieldCatalog.ItemCount] = FieldValue.Of(reservation.Items.Count),
            [FieldCatalog.CustomerIsGuest] = FieldValue.Of(customer.IsGuest),
            [FieldCatalog.CustomerTier] = FieldValue.Of(customer.Tier.ToString()),
            [FieldCatalog.HistoryCompletedCount] = FieldValue.Of(history?.CompletedCount ?? 0),
            [FieldCatalog.HistoryNoShowCount] = FieldValue.Of(history?.NoShowCount ?? 0),
            [FieldCatalog.HistoryCancelledCount] = FieldValue.Of(history?.CancelledCount ?? 0),
            [FieldCatalog.HistoryLateCancelledCount] = FieldValue.Of(history?.LateCancelledCount ?? 0),
            [FieldCatalog.HistoryPaymentExpiredCount] = FieldValue.Of(history?.PaymentExpiredCount ?? 0),
            [FieldCatalog.HistoryExists] = FieldValue.Of(history is not null),
            [FieldCatalog.LocalHour] = FieldValue.Of(localStart.Hour),
            [FieldCatalog.DayOfWeek] = FieldValue.Of(localStart.DayOfWeek.ToString().ToUpperInvariant()),
            [FieldCatalog.IsPeak] = FieldValue.Of(context.Calendar.IsPeak(reservation)),
            [FieldCatalog.LeadTimeHours] = FieldValue.Of(Hours(reservation.EarliestStart - reservation.RequestedAt)),
            [FieldCatalog.DurationMinutes] = FieldValue.Of((decimal)(latestEnd - reservation.EarliestStart).Ticks / TimeSpan.TicksPerMinute),
            [FieldCatalog.DemandOccupancyRate] = demand is null ? FieldValue.Null(FieldType.Number) : FieldValue.Of(demand.OccupancyRate),
            [FieldCatalog.DemandWaitlistCount] = demand is null ? FieldValue.Null(FieldType.Number) : FieldValue.Of(demand.WaitlistCount)
        };

        foreach (var (key, type) in metadataKeys)
        {
            reservation.Metadata.TryGetValue(key, out var raw);
            values[FieldCatalog.MetadataPrefix + key] = Metadata(raw, type);
        }

        return new PolicyFacts(values);
    }

    /// <summary>Giá trị của một trường.</summary>
    /// <param name="path">Đường dẫn trường đã qua bộ kiểm (trường cố định hoặc metadata đã khai báo).</param>
    /// <exception cref="ArgumentException">Khi đường dẫn không có trong danh mục hoặc metadata chưa khai báo.</exception>
    public FieldValue Get(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _values.TryGetValue(path, out var value)
            ? value
            : throw new ArgumentException($"Trường '{path}' không có trong danh mục hoặc chưa được khai báo.", nameof(path));
    }

    /// <summary>Thử lấy giá trị của một trường; <c>false</c> khi trường không có trong danh mục hoặc chưa được khai báo.</summary>
    /// <param name="path">Đường dẫn trường.</param>
    /// <param name="value">Giá trị khi tìm thấy.</param>
    public bool TryGet(string path, out FieldValue value)
    {
        ArgumentNullException.ThrowIfNull(path);
        return _values.TryGetValue(path, out value);
    }

    private static decimal Hours(TimeSpan span) =>
        Math.Round((decimal)span.Ticks / TimeSpan.TicksPerHour, 2, MidpointRounding.AwayFromZero);

    private static FieldValue Metadata(string? raw, FieldType type)
    {
        if (raw is null)
        {
            return FieldValue.Null(type);
        }

        return type switch
        {
            FieldType.Number => decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var number)
                ? FieldValue.Of(number)
                : FieldValue.Null(FieldType.Number),
            FieldType.Bool => bool.TryParse(raw, out var flag) ? FieldValue.Of(flag) : FieldValue.Null(FieldType.Bool),
            _ => FieldValue.Of(raw)
        };
    }
}
