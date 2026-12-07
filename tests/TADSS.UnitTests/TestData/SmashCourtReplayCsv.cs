using System.Globalization;
using System.Text;
using System.Text.Json;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;

namespace TADSS.UnitTests.TestData;

/// <summary>
/// Đọc <c>data/private/smashcourt_bookings.csv</c> thành reservation theo **cùng quy tắc** với <c>tools/evidence/replay.py</c>
/// (<c>_build_request</c>, <c>reject_reason</c>, <c>tier_for_rank</c>, <c>_parse_item</c>): giờ chi nhánh <c>Asia/Ho_Chi_Minh</c>, VND,
/// <c>channel = source</c>, <c>totalPrice = final_total</c>, mỗi phần tử của cột <c>items</c> (ngày + giờ địa phương) là một item,
/// hạng theo <c>tier_rank</c> (rank &gt; 5 gộp DIAMOND, trống là STANDARD), khách không có <c>customer_id</c> là vãng lai, lịch sử luôn gửi.
/// Bỏ đơn không có hóa đơn hoặc không có sân. Không dời thời gian như replay (hai strategy nhận cùng một đầu vào nên không cần).
/// </summary>
internal static class SmashCourtReplayCsv
{
    public const string FileName = "smashcourt_bookings.csv";

    private static readonly CustomerTier[] Tiers = Enum.GetValues<CustomerTier>();

    /// <summary>Mã booking và reservation của mọi đơn gửi được.</summary>
    public static IReadOnlyList<(string BookingId, Reservation Reservation)> Load()
    {
        var lines = ReadRecords(File.ReadAllText(RepositoryPaths.Resolve("data", "private", FileName), Encoding.UTF8));
        var header = lines[0];
        int Column(string name) => Array.IndexOf(header, name) is var index and >= 0
            ? index
            : throw new InvalidOperationException($"CSV thiếu cột {name}.");

        var result = new List<(string, Reservation)>();
        foreach (var row in lines.Skip(1).Where(row => row is not [""]))
        {
            if (row.Length != header.Length)
            {
                throw new InvalidOperationException($"Dòng CSV có {row.Length} cột, header có {header.Length}.");
            }

            var finalTotal = row[Column("final_total")];
            var items = Items(row[Column("items")]);
            if (finalTotal.Length == 0 || items.Count == 0)
            {
                continue;
            }

            var customerId = row[Column("customer_id")];
            var isGuest = customerId.Length == 0;
            var rank = row[Column("tier_rank")];
            var tier = isGuest || rank.Length == 0 || int.Parse(rank, CultureInfo.InvariantCulture) < 1
                ? CustomerTier.STANDARD
                : Tiers[Math.Min(int.Parse(rank, CultureInfo.InvariantCulture), Tiers.Length) - 1];
            int Count(string column) => int.Parse(row[Column(column)], CultureInfo.InvariantCulture);
            var history = new CustomerHistory(Count("history_completed"), Count("history_no_show"), Count("history_cancelled"),
                Count("history_late_cancelled"), Count("history_payment_expired"), null);
            var customer = new CustomerProfile(isGuest, isGuest ? null : Guid.Parse(customerId), tier, null, history);

            result.Add((row[Column("booking_id")], new Reservation(
                Guid.Parse(row[Column("booking_id")]), Guid.Parse(row[Column("branch_id")]), DomainTestData.HoChiMinh, items, customer,
                decimal.Parse(finalTotal, CultureInfo.InvariantCulture), "VND", Enum.Parse<Channel>(row[Column("source")]),
                DateTimeOffset.Parse(row[Column("created_at")], CultureInfo.InvariantCulture), null, null)));
        }

        return result;
    }

    private static List<ReservationItem> Items(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray().Select(element =>
        {
            var day = DateOnly.ParseExact(element.GetProperty("date").GetString() ?? string.Empty, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            DateTimeOffset At(string key) => Local(day.ToDateTime(TimeOnly.Parse(element.GetProperty(key).GetString() ?? string.Empty, CultureInfo.InvariantCulture)));
            return new ReservationItem(
                Guid.Parse(element.GetProperty("court_id").GetString() ?? string.Empty),
                Guid.Parse(element.GetProperty("court_type_id").GetString() ?? string.Empty),
                At("start_time"), At("end_time"), element.GetProperty("price").GetDecimal());
        }).ToList();
    }

    private static DateTimeOffset Local(DateTime local) => new(local, DomainTestData.HoChiMinh.GetUtcOffset(local));

    // CSV theo RFC 4180: trường trong ngoặc kép, "" là một dấu ngoặc kép, xuống dòng trong ngoặc là dữ liệu.
    private static List<string[]> ReadRecords(string text)
    {
        var records = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') { quoted = false; }
                else { field.Append(c); }
                continue;
            }

            switch (c)
            {
                case '"': quoted = true; break;
                case ',': fields.Add(field.ToString()); field.Clear(); break;
                case '\r': break;
                case '\n': fields.Add(field.ToString()); field.Clear(); records.Add(fields.ToArray()); fields.Clear(); break;
                default: field.Append(c); break;
            }
        }

        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            records.Add(fields.ToArray());
        }

        return records;
    }
}
