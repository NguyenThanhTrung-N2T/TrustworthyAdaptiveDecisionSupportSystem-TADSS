using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using TADSS.Strategies.RiskAdjusted;
using Xunit;

namespace TADSS.UnitTests.TestData;

/// <summary>
/// Đọc các file vector của <c>RiskAdjusted</c> (sinh bằng <c>tools/evidence/risk_vectors.py</c> và <c>risk_vector_samples.py</c> từ
/// <c>appsettings.json</c>, không sửa tay): <see cref="NamedFile"/> (ca có tên, UT-18), <see cref="SampledFile"/> (500 mẫu ngẫu nhiên có seed) và
/// <see cref="ReplayFile"/> (đơn thật SmashCourt đã ẩn danh) — hai file sau là vector đối chiếu Python ↔ C# của T10. Mỗi ca gồm khách (hạng, bộ đếm),
/// đơn (phút đặt trước tính từ <c>requestedAt</c>, tổng tiền, tiền tệ), sự kiện có ngày nếu có (tuổi theo phút trước <c>requestedAt</c>, T26), nửa đời
/// riêng của ca nếu có, quyết định nền và kỳ vọng do <c>risk_table.score</c> tính; chân dung khách
/// P0…P10 lấy bộ đếm ở <see cref="CustomerPersonas"/>.
/// </summary>
internal static class RiskAdjustedVectors
{
    /// <summary>Ca có tên (chân dung, ma trận nền, biên).</summary>
    public const string NamedFile = "RiskAdjustedVectors.json";

    /// <summary>500 mẫu ngẫu nhiên có seed.</summary>
    public const string SampledFile = "RiskAdjustedSampledVectors.json";

    /// <summary>Đơn thật SmashCourt đã ẩn danh (không có <c>requestedAt</c> vì chuỗi ngày bị cấm trong file; dùng mốc của dữ liệu test).</summary>
    public const string ReplayFile = "RiskAdjustedReplayVectors.json";

    private static readonly ConcurrentDictionary<string, Lazy<VectorDocument>> Loaded = new(StringComparer.Ordinal);

    /// <summary>Ba file vector.</summary>
    public static IReadOnlyList<string> Files { get; } = [NamedFile, SampledFile, ReplayFile];

    /// <summary>Nội dung file ca có tên.</summary>
    public static VectorDocument Document => Of(NamedFile);

    /// <summary>Id của mọi ca có tên (cho <c>[MemberData]</c>).</summary>
    public static TheoryData<string> CaseIds => CaseIdsOf(NamedFile);

    /// <summary>Đường dẫn file vector <paramref name="file"/> trong repo.</summary>
    public static string PathOf(string file) => RepositoryPaths.Resolve("tests", "TADSS.UnitTests", "TestData", file);

    /// <summary>Nội dung file vector <paramref name="file"/> (đọc một lần).</summary>
    public static VectorDocument Of(string file) =>
        Loaded.GetOrAdd(file, name => new Lazy<VectorDocument>(() => Load(name))).Value;

    /// <summary>Id của mọi ca trong <paramref name="file"/> (cho <c>[MemberData]</c>).</summary>
    public static TheoryData<string> CaseIdsOf(string file)
    {
        var data = new TheoryData<string>();
        foreach (var vector in Of(file).Cases)
        {
            data.Add(vector.Id);
        }

        return data;
    }

    /// <summary>Ca có tên theo id; không có thì ném lỗi.</summary>
    public static RiskVector Get(string id) => Get(NamedFile, id);

    /// <summary>Ca theo id trong <paramref name="file"/>; không có thì ném lỗi.</summary>
    public static RiskVector Get(string file, string id) =>
        Of(file).Cases.SingleOrDefault(vector => vector.Id == id)
        ?? throw new InvalidOperationException($"{file} không có ca '{id}'.");

    private static VectorDocument Load(string file)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(PathOf(file)));
        var root = json.RootElement;
        var thresholds = root.GetProperty("thresholds");
        var tables = root.TryGetProperty("syntheticTables", out var synthetic)
            ? synthetic.EnumerateObject().ToDictionary(
                property => property.Name,
                property => property.Value.Deserialize<RiskTableOptions>()
                    ?? throw new InvalidOperationException($"Bảng tổng hợp {property.Name} rỗng."))
            : new Dictionary<string, RiskTableOptions>();
        int? replayable = root.TryGetProperty("replayableBookings", out var bookings) ? bookings.GetInt32() : null;
        var requestedAt = root.TryGetProperty("requestedAt", out var requested)
            ? DateTimeOffset.Parse(requested.GetString() ?? string.Empty, CultureInfo.InvariantCulture)
            : DomainTestData.CreateReservation().RequestedAt;
        return new VectorDocument(
            file,
            requestedAt,
            thresholds.GetProperty("NoShowReviewThreshold").GetInt32(),
            thresholds.GetProperty("PaymentExpiryRejectThreshold").GetInt32(),
            replayable,
            tables,
            root.GetProperty("cases").EnumerateArray().Select(item => ReadCase(file, requestedAt, item)).ToList());
    }

    private static RiskVector ReadCase(string file, DateTimeOffset requestedAt, JsonElement item)
    {
        var customer = item.GetProperty("customer");
        var reservation = item.GetProperty("reservation");
        var baseDecision = item.GetProperty("base");
        var expected = item.GetProperty("expected");
        return new RiskVector(
            Text(file, item, "id"),
            item.GetProperty("persona").GetString(),
            Text(file, item, "table"),
            customer.GetProperty("guest").GetBoolean(),
            Enum.Parse<CustomerTier>(Text(file, customer, "tier")),
            ReadHistory(customer.GetProperty("history"), requestedAt, customer.TryGetProperty("events", out var events) ? events : (JsonElement?)null),
            requestedAt,
            reservation.GetProperty("leadMinutes").GetInt32(),
            Number(reservation, "totalPrice") ?? 0m,
            Text(file, reservation, "currency"),
            item.TryGetProperty("halfLifeDays", out var halfLife) ? halfLife.GetInt32() : null,
            Text(file, baseDecision, "source"),
            Enum.Parse<DecisionStatus>(Text(file, baseDecision, "status")),
            Number(baseDecision, "rate"),
            new RiskExpectation(
                Enum.Parse<DecisionStatus>(Text(file, expected, "status")),
                Number(expected, "rate"),
                Text(file, expected, "path"),
                expected.GetProperty("raised").GetBoolean(),
                Number(expected, "customerP"),
                Number(expected, "riskRate"),
                expected.GetProperty("leadCell").GetString(),
                Integer(expected, "adverseTotal"),
                Integer(expected, "settledTotal"),
                Integer(expected, "completionsToBase") is { } z ? (int)z : null,
                expected.GetProperty("completionsUnreachable").GetBoolean(),
                Integer(expected, "adverseCount") is { } adverse ? (int)adverse : null,
                Integer(expected, "settledCount") is { } settled ? (int)settled : null,
                Number(expected, "depositAmount"),
                Integer(expected, "noShowRemaining"),
                Integer(expected, "paymentExpiryRemaining"),
                expected.TryGetProperty("decay", out var decay) ? ReadDecay(decay) : null));
    }

    private static DecayExpectation ReadDecay(JsonElement decay)
    {
        var last = decay.GetProperty("lastAdverse");
        return new DecayExpectation(
            Number(decay, "weightedAdverse") ?? 0m,
            last.ValueKind == JsonValueKind.Null ? null : Enum.Parse<CustomerHistoryEventType>(last.GetProperty("type").GetString() ?? string.Empty),
            last.ValueKind == JsonValueKind.Null ? null : last.GetProperty("ageMinutes").GetInt64(),
            decay.GetProperty("completedSince").GetInt32(),
            decay.GetProperty("oldestAgeMinutes").GetInt64());
    }

    // Sự kiện ghi tuổi theo phút trước requestedAt (ẩn danh) ⇒ occurredAt = requestedAt − tuổi
    private static CustomerHistory? ReadHistory(JsonElement history, DateTimeOffset requestedAt, JsonElement? events) =>
        history.ValueKind == JsonValueKind.Null
            ? null
            : new CustomerHistory(
                completedCount: history.GetProperty("Completed").GetInt32(),
                noShowCount: history.GetProperty("NoShow").GetInt32(),
                cancelledCount: history.GetProperty("Cancelled").GetInt32(),
                lateCancelledCount: history.GetProperty("LateCancelled").GetInt32(),
                paymentExpiredCount: history.GetProperty("PaymentExpired").GetInt32(),
                lastCompletedAt: null,
                events: events is { } list
                    ? list.EnumerateArray().Select(item => new CustomerHistoryEvent(
                        Enum.Parse<CustomerHistoryEventType>(item.GetProperty("type").GetString() ?? string.Empty),
                        requestedAt.AddMinutes(-item.GetProperty("ageMinutes").GetInt64()))).ToList()
                    : []);

    private static string Text(string file, JsonElement element, string name) =>
        element.GetProperty(name).GetString() ?? throw new InvalidOperationException($"Thiếu '{name}' trong {file}.");

    private static decimal? Number(JsonElement element, string name) =>
        element.GetProperty(name).GetString() is { } text ? decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture) : null;

    private static long? Integer(JsonElement element, string name) =>
        element.GetProperty(name).ValueKind == JsonValueKind.Null ? null : element.GetProperty(name).GetInt64();

    /// <summary>Toàn bộ một file vector; <paramref name="ReplayableBookings"/> = số đơn replay được (chỉ file đơn thật).</summary>
    internal sealed record VectorDocument(
        string File,
        DateTimeOffset RequestedAt,
        int NoShowReviewThreshold,
        int PaymentExpiryRejectThreshold,
        int? ReplayableBookings,
        IReadOnlyDictionary<string, RiskTableOptions> SyntheticTables,
        IReadOnlyList<RiskVector> Cases);

    /// <summary>
    /// Một ca: <paramref name="BaseSource"/> = <c>default</c> (Default theo appsettings), <c>default-deploy</c> (Default bật giảm cọc giờ thấp điểm
    /// như bản deploy) hoặc <c>stub</c> (nền giả trả đúng <paramref name="BaseStatus"/> / <paramref name="BaseRate"/>); giờ chơi =
    /// <paramref name="RequestedAt"/> + <paramref name="LeadMinutes"/>.
    /// </summary>
    internal sealed record RiskVector(
        string Id,
        string? Persona,
        string Table,
        bool Guest,
        CustomerTier Tier,
        CustomerHistory? History,
        DateTimeOffset RequestedAt,
        int LeadMinutes,
        decimal TotalPrice,
        string Currency,
        int? HalfLifeDays,
        string BaseSource,
        DecisionStatus BaseStatus,
        decimal? BaseRate,
        RiskExpectation Expected);

    /// <summary>
    /// Kỳ vọng: <paramref name="Path"/> = <c>base</c> (trả nguyên nền), <c>currency-skip</c> (nền + dòng bỏ qua bảng) hoặc <c>scored</c> (đã chấm);
    /// <paramref name="CustomerP"/> là p̂ khách và <paramref name="RiskRate"/> là r_risk, cùng làm tròn 4 chữ số; <paramref name="LeadCell"/> là tên ô đặt
    /// trước, <paramref name="AdverseTotal"/> / <paramref name="SettledTotal"/> là k / n không chặn (dòng lý do đầu); <paramref name="CompletionsUnreachable"/> = bị nâng với nền thấp hơn <c>RLo</c>
    /// (Z = null, đến chơi thêm bao nhiêu lần cũng không về nền); <paramref name="AdverseCount"/> / <paramref name="SettledCount"/> là k / n của
    /// <c>riskAssessment</c> (chặn ở <c>int.MaxValue</c>); hai số "còn bao nhiêu lần" là <c>null</c> khi dòng đó không hiện.
    /// </summary>
    internal sealed record RiskExpectation(
        DecisionStatus Status,
        decimal? Rate,
        string Path,
        bool Raised,
        decimal? CustomerP,
        decimal? RiskRate,
        string? LeadCell,
        long? AdverseTotal,
        long? SettledTotal,
        int? CompletionsToBase,
        bool CompletionsUnreachable,
        int? AdverseCount,
        int? SettledCount,
        decimal? DepositAmount,
        long? NoShowRemaining,
        long? PaymentExpiryRemaining,
        DecayExpectation? Decay);

    /// <summary>
    /// Kỳ vọng phần thời gian (T26, chỉ ca có sự kiện): k sau suy giảm (4 chữ số), thiệt hại mới nhất trong danh sách (null khi mọi thiệt hại nằm
    /// ngoài danh sách), số lần chơi đủ từ đó và tuổi (phút) của sự kiện cũ nhất.
    /// </summary>
    internal sealed record DecayExpectation(
        decimal WeightedAdverse,
        CustomerHistoryEventType? LastAdverseType,
        long? LastAdverseAgeMinutes,
        int CompletedSince,
        long OldestAgeMinutes);
}
