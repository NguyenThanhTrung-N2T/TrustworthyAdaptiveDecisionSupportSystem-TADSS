using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;

namespace TADSS.Strategies.RiskAdjusted;

/// <summary>
/// Bảng rủi ro đã kiểm tra, bất biến: tiền tệ, bộ đếm của miền (tên chuẩn, sắp thứ tự), ô gốc, bốn ô đặt trước và SHA-256 nội dung.
/// SHA-256 tính trên dạng chuẩn của nội dung (không gồm id), nên đổi thứ tự khóa, khoảng trắng hay thứ tự bộ đếm trong cấu hình
/// không đổi mã băm, còn sửa bất kỳ số nào thì đổi; mã băm đi trong <c>reasons</c> để truy vết đúng bảng đã dùng.
/// Không I/O, thread-safe.
/// </summary>
public sealed class RiskTable
{
    // Lưới ô đặt trước cố định: tên ô và số ngày nguyên lớn nhất của ô; quá ô cuối vẫn vào ô cuối
    private static readonly (string Name, int MaxDays)[] LeadTimeCellBounds =
        [("Days0To7", 7), ("Days8To30", 30), ("Days31To90", 90), ("Days91To180", 180)];

    private readonly (int N, int K)[] _leadTimeCells;

    /// <summary>Khởi tạo từ cấu hình của một bảng; kiểm tra bằng <see cref="RiskTableOptions.Validate"/>.</summary>
    /// <param name="id">Id bảng (khóa trong <c>Tables</c>).</param>
    /// <param name="options">Cấu hình bảng.</param>
    /// <exception cref="ArgumentException">Khi id rỗng hoặc bảng không hợp lệ.</exception>
    public RiskTable(string id, RiskTableOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate(id);

        // Validate đã bảo đảm Root và đủ bốn ô đặt trước khác null
        var root = options.Root ?? throw new ArgumentException($"Tables:{id}:Root bị thiếu.", nameof(options));
        var cells = options.LeadTimeCells ?? throw new ArgumentException($"Tables:{id}:LeadTimeCells bị thiếu.", nameof(options));

        Id = id;
        Currency = options.Currency;
        LossCounters = Canonicalize(options.LossCounters);
        ExposureCounters = Canonicalize(options.ExposureCounters);
        RootN = root.N;
        RootK = root.K;
        _leadTimeCells = new[] { cells.Days0To7, cells.Days8To30, cells.Days31To90, cells.Days91To180 }
            .Select((cell, index) => cell is null
                ? throw new ArgumentException($"Tables:{id}:LeadTimeCells:{LeadTimeCellBounds[index].Name} bị thiếu.", nameof(options))
                : (cell.N, cell.K))
            .ToArray();
        ContentSha256 = ComputeSha256();
    }

    /// <summary>Tên bốn ô đặt trước theo thứ tự chỉ số (<c>Days0To7</c>, <c>Days8To30</c>, <c>Days31To90</c>, <c>Days91To180</c>).</summary>
    public static IReadOnlyList<string> LeadTimeCellNames { get; } = Array.AsReadOnly(LeadTimeCellBounds.Select(bound => bound.Name).ToArray());

    /// <summary>Id bảng.</summary>
    public string Id { get; }

    /// <summary>Mã tiền tệ của dữ liệu học.</summary>
    public string Currency { get; }

    /// <summary>Bộ đếm thiệt hại (tên chuẩn, sắp thứ tự).</summary>
    public IReadOnlyList<string> LossCounters { get; }

    /// <summary>Bộ đếm đơn đã kết thúc (tên chuẩn, sắp thứ tự).</summary>
    public IReadOnlyList<string> ExposureCounters { get; }

    /// <summary>Số đơn đã kết thúc của ô gốc (&gt; 0).</summary>
    public int RootN { get; }

    /// <summary>Số đơn có thiệt hại của ô gốc.</summary>
    public int RootK { get; }

    /// <summary>SHA-256 (64 ký tự hex thường) của dạng chuẩn nội dung bảng.</summary>
    public string ContentSha256 { get; }

    /// <summary>
    /// Chỉ số ô đặt trước của một khoảng đặt trước: số ngày nguyên làm tròn xuống, ≤ 7 ⇒ 0, ≤ 30 ⇒ 1, ≤ 90 ⇒ 2, còn lại ⇒ 3
    /// (đặt sau giờ bắt đầu, tức khoảng âm, vào ô 0; quá 180 ngày vào ô 3).
    /// </summary>
    /// <param name="leadTime">Giờ bắt đầu sớm nhất của đơn trừ thời điểm gửi yêu cầu.</param>
    public static int LeadTimeCellIndex(TimeSpan leadTime)
    {
        // Chia nguyên làm tròn xuống (kể cả khi âm), không qua số thực
        var days = leadTime.Ticks / TimeSpan.TicksPerDay;
        if (leadTime.Ticks % TimeSpan.TicksPerDay < 0)
        {
            days--;
        }

        for (var index = 0; index < LeadTimeCellBounds.Length; index++)
        {
            if (days <= LeadTimeCellBounds[index].MaxDays)
            {
                return index;
            }
        }

        return LeadTimeCellBounds.Length - 1;
    }

    /// <summary>Số đơn đã kết thúc và số đơn có thiệt hại của một ô đặt trước.</summary>
    /// <param name="index">Chỉ số ô (0..3, xem <see cref="LeadTimeCellIndex"/>).</param>
    /// <exception cref="ArgumentOutOfRangeException">Khi chỉ số ngoài 0..3.</exception>
    public (int N, int K) LeadTimeCell(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _leadTimeCells.Length);
        return _leadTimeCells[index];
    }

    /// <summary>Số thiệt hại <c>k</c> của khách: tổng các bộ đếm trong <see cref="LossCounters"/>.</summary>
    /// <param name="history">Lịch sử khách.</param>
    public long AdverseCount(CustomerHistory history) => Sum(history, LossCounters);

    /// <summary>Số đơn đã kết thúc <c>n</c> của khách: tổng các bộ đếm trong <see cref="ExposureCounters"/> (luôn ≥ <see cref="AdverseCount"/>).</summary>
    /// <param name="history">Lịch sử khách.</param>
    public long SettledCount(CustomerHistory history) => Sum(history, ExposureCounters);

    /// <summary>
    /// Số thiệt hại có trọng số theo thời gian (Mục 3.2 ý 4, P6-86): không có sự kiện ⇒ đúng <see cref="AdverseCount"/> (như không suy giảm);
    /// có sự kiện ⇒ mỗi sự kiện thiệt hại trong danh sách mang <see cref="RiskEventWeight.Of"/> theo tuổi của nó, thiệt hại ngoài danh sách
    /// (bộ đếm trừ số sự kiện thiệt hại được gửi) lấy trọng số của sự kiện cũ nhất trong danh sách. <c>n</c> không suy giảm.
    /// </summary>
    /// <param name="history">Lịch sử khách.</param>
    /// <param name="requestedAt">Thời điểm gửi yêu cầu (gốc tính tuổi).</param>
    /// <param name="halfLifeDays">Nửa đời (ngày).</param>
    public decimal WeightedAdverseCount(CustomerHistory history, DateTimeOffset requestedAt, int halfLifeDays)
    {
        var count = AdverseCount(history);
        var events = history.Events;
        if (events.Count == 0)
        {
            return count;
        }

        var listed = events.Where(item => IsLoss(item.Type)).ToList();
        var oldestWeight = RiskEventWeight.Of(AgeTicks(requestedAt, events[^1]), halfLifeDays);
        return listed.Sum(item => RiskEventWeight.Of(AgeTicks(requestedAt, item), halfLifeDays)) + (count - listed.Count) * oldestWeight;
    }

    /// <summary>Loại sự kiện có thuộc bộ đếm thiệt hại của bảng không.</summary>
    /// <param name="type">Loại sự kiện.</param>
    public bool IsLoss(CustomerHistoryEventType type) => LossCounters.Contains(CounterOf(type), StringComparer.Ordinal);

    /// <summary>Tuổi của sự kiện (tick) tính từ <paramref name="requestedAt"/>.</summary>
    /// <param name="requestedAt">Thời điểm gửi yêu cầu.</param>
    /// <param name="historyEvent">Sự kiện.</param>
    public static long AgeTicks(DateTimeOffset requestedAt, CustomerHistoryEvent historyEvent)
    {
        ArgumentNullException.ThrowIfNull(historyEvent);
        return (requestedAt - historyEvent.OccurredAt).Ticks;
    }

    private static string CounterOf(CustomerHistoryEventType type) => type switch
    {
        CustomerHistoryEventType.COMPLETED => "Completed",
        CustomerHistoryEventType.NO_SHOW => "NoShow",
        CustomerHistoryEventType.CANCELLED => "Cancelled",
        CustomerHistoryEventType.LATE_CANCELLED => "LateCancelled",
        CustomerHistoryEventType.PAYMENT_EXPIRED => "PaymentExpired",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Loại sự kiện không được hỗ trợ.")
    };

    private static long Sum(CustomerHistory history, IReadOnlyList<string> counters)
    {
        ArgumentNullException.ThrowIfNull(history);
        return counters.Sum(counter => (long)CounterValue(history, counter));
    }

    private static int CounterValue(CustomerHistory history, string counter) => counter switch
    {
        "Completed" => history.CompletedCount,
        "NoShow" => history.NoShowCount,
        "Cancelled" => history.CancelledCount,
        "LateCancelled" => history.LateCancelledCount,
        "PaymentExpired" => history.PaymentExpiredCount,
        _ => throw new ArgumentOutOfRangeException(nameof(counter), counter, "Bộ đếm không được hỗ trợ.")
    };

    // Tên chuẩn theo RiskTableOptions.SupportedCounters (cấu hình không phân biệt hoa thường), sắp thứ tự để thứ tự khai báo không có nghĩa
    private static IReadOnlyList<string> Canonicalize(IEnumerable<string> counters) =>
        Array.AsReadOnly(counters
            .Select(counter => RiskTableOptions.SupportedCounters.First(name => string.Equals(name, counter, StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.Ordinal)
            .ToArray());

    private string ComputeSha256()
    {
        var lines = new List<string>
        {
            $"Currency={Currency}",
            $"LossCounters={string.Join(',', LossCounters)}",
            $"ExposureCounters={string.Join(',', ExposureCounters)}",
            $"Root={FormatCell(RootN, RootK)}"
        };
        lines.AddRange(_leadTimeCells.Select((cell, index) => $"LeadTimeCells:{LeadTimeCellBounds[index].Name}={FormatCell(cell.N, cell.K)}"));

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines)));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string FormatCell(int n, int k) =>
        string.Create(CultureInfo.InvariantCulture, $"{n}/{k}");
}
