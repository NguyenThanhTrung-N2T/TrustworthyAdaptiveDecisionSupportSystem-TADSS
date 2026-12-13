using FluentAssertions;
using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using TADSS.Strategies.RiskAdjusted;
using TADSS.UnitTests.TestData;
using Xunit;
using static TADSS.UnitTests.TestData.RiskAdjustedVectors;

namespace TADSS.UnitTests.Strategies;

/// <summary>
/// Phần thời gian của <see cref="RiskAdjustedDecisionStrategy"/> (T26, contract v3 <c>history.events</c>, plan Mục 3.2 ý 4). UT-18: không đến 3 ngày
/// trước nặng hơn 2 năm trước, P9 400 ngày nhẹ hơn P1 và 1.000 ngày về nền; cùng thời điểm viết <c>+07:00</c> và <c>Z</c> cho cùng quyết định;
/// <c>HalfLifeDays</c> rất lớn trùng kết quả không suy giảm; request không có sự kiện không phụ thuộc <c>HalfLifeDays</c>. UT-20 (lưới tất định):
/// đẩy mọi sự kiện lùi xa hơn không làm tăng cọc; thêm sự kiện <c>COMPLETED</c> mới nhất không làm tăng cọc khi danh sách &lt; 20 sự kiện
/// (danh sách đầy là giới hạn đã biết, ghim bằng <see cref="EvaluateAsync_FullListPushOut_RaisesDepositAsKnownLimit"/>, plan Mục 11.3).
/// Số kỳ vọng của từng ca thời gian nằm trong file vector (<see cref="RiskAdjustedDecisionStrategyVectorTests"/>).
/// </summary>
public class RiskAdjustedDecisionStrategyTimeTests
{
    private const string Table = "smashcourt-v1";
    private static readonly DateTimeOffset RequestedAt = Document.RequestedAt;

    private static async Task<StrategyDecision> DecideAsync(RiskVector vector, CustomerHistory? history = null, int? halfLifeDays = null)
    {
        var strategy = new RiskAdjustedDecisionStrategy(
            RiskAdjustedVectorStrategies.Options(vector.Table, halfLifeDays ?? vector.HalfLifeDays), RiskAdjustedVectorStrategies.Base(vector),
            RiskAdjustedVectorStrategies.AppsettingsDefaultOptions.NoShowReviewThreshold,
            RiskAdjustedVectorStrategies.AppsettingsDefaultOptions.PaymentExpiryRejectThreshold);
        return await strategy.EvaluateAsync(RiskAdjustedVectorStrategies.Reservation(vector, history), DomainTestData.CreateContext(), CancellationToken.None);
    }

    private static CustomerHistory NoShow(params CustomerHistoryEvent[] events) => new(0, 1, 0, 0, 0, null, events);

    [Fact]
    [Trait("CatalogId", "UT-18")]
    public async Task EvaluateAsync_RecentNoShow_WeighsMoreThanOldNoShow()
    {
        async Task<decimal?> Rate(string id) => (await DecideAsync(Get(id))).DepositRate;

        (await Rate("time-no-show-3d")).Should().BeGreaterThan(await Rate("time-no-show-730d") ?? 1m);
        (await Rate("P9")).Should().BeLessThan(await Rate("P1") ?? 0m).And.BeGreaterThan(0.5m);
        (await Rate("P9b")).Should().Be(0.5m, "không đến cách đây 1.000 ngày ⇒ về mức nền");
        (await Rate("time-no-show-1-minute")).Should().Be(await Rate("P1"), "sự kiện sát requestedAt gần như không suy giảm");
    }

    [Fact]
    [Trait("CatalogId", "UT-18")]
    public async Task EvaluateAsync_SameInstantWrittenWithDifferentOffsets_GivesSameDecision()
    {
        var vector = Get("P9");
        var local = RequestedAt.AddDays(-CustomerPersonas.P9NoShowAgeDays).ToOffset(TimeSpan.FromHours(7));
        var utc = local.ToUniversalTime();

        var fromLocal = await DecideAsync(vector, NoShow(new CustomerHistoryEvent(CustomerHistoryEventType.NO_SHOW, local)));
        var fromUtc = await DecideAsync(vector, NoShow(new CustomerHistoryEvent(CustomerHistoryEventType.NO_SHOW, utc)));

        utc.Offset.Should().Be(TimeSpan.Zero);
        fromUtc.DepositRate.Should().Be(fromLocal.DepositRate);
        fromUtc.ReasonCode.Should().Be(fromLocal.ReasonCode);
        fromUtc.Reasons.Should().Equal(fromLocal.Reasons);
        fromUtc.RiskAssessment.Should().BeEquivalentTo(fromLocal.RiskAssessment);
        var lastAdverse = fromUtc.RiskAssessment?.LastAdverseAt ?? throw new InvalidOperationException("P9 400 ngày bị nâng nên phải có lastAdverseAt.");
        lastAdverse.Should().Be(utc);
        lastAdverse.Offset.Should().Be(TimeSpan.Zero, "giữ nguyên thời điểm client gửi");
    }

    [Theory]
    [Trait("CatalogId", "UT-18")]
    [InlineData(3)]
    [InlineData(400)]
    [InlineData(730)]
    public async Task EvaluateAsync_HugeHalfLife_MatchesUndecayedDecision(int ageDays)
    {
        var vector = Get("P1");
        var undecayed = await DecideAsync(vector);

        var decayed = await DecideAsync(vector, NoShow(new CustomerHistoryEvent(CustomerHistoryEventType.NO_SHOW, RequestedAt.AddDays(-ageDays))), int.MaxValue);

        decayed.DepositRate.Should().Be(undecayed.DepositRate);
        decayed.ReasonCode.Should().Be(undecayed.ReasonCode);
        decayed.RiskAssessment?.RiskScore.Should().Be(undecayed.RiskAssessment?.RiskScore);
        decayed.RiskAssessment?.CompletionsToBaseRate.Should().Be(undecayed.RiskAssessment?.CompletionsToBaseRate);
        decayed.RiskAssessment?.LastAdverseAt.Should().Be(RequestedAt.AddDays(-ageDays));
        undecayed.RiskAssessment?.LastAdverseAt.Should().BeNull("request không có sự kiện thì không biết ngày thiệt hại");
    }

    /// <summary>Không có sự kiện ⇒ tính như trước T26: mọi ca đã chấm của file ca có tên cho đúng cùng quyết định với nửa đời 1 ngày và rất lớn.</summary>
    [Fact]
    [Trait("CatalogId", "UT-18")]
    public async Task EvaluateAsync_NoEvents_DoesNotDependOnHalfLife()
    {
        var vectors = Document.Cases.Where(vector => vector.History is { Events.Count: 0 } && vector.Expected.Path == "scored").ToList();

        vectors.Should().HaveCountGreaterThan(30);
        foreach (var vector in vectors)
        {
            var shortLife = await DecideAsync(vector, halfLifeDays: 1);
            var longLife = await DecideAsync(vector, halfLifeDays: int.MaxValue);

            shortLife.DepositRate.Should().Be(vector.Expected.Rate, vector.Id);
            longLife.DepositRate.Should().Be(shortLife.DepositRate, vector.Id);
            longLife.Reasons.Should().Equal(shortLife.Reasons, vector.Id);
        }
    }

    // Lưới UT-20: khách smashcourt-v1 có 1…19 sự kiện ngẫu nhiên (thiệt hại một phần trong danh sách), nền giả 0,2…0,75
    private static IEnumerable<(CustomerHistory History, decimal BaseRate, int Seed)> TimeGrid()
    {
        var random = new Random(20261215);
        CustomerHistoryEventType[] types = [CustomerHistoryEventType.COMPLETED, CustomerHistoryEventType.NO_SHOW, CustomerHistoryEventType.LATE_CANCELLED,
            CustomerHistoryEventType.CANCELLED, CustomerHistoryEventType.PAYMENT_EXPIRED];
        for (var index = 0; index < 150; index++)
        {
            var count = random.Next(1, 20);
            var ages = Enumerable.Range(0, count).Select(_ => random.Next(1, 1500 * 1440)).Order().ToList();
            var kinds = ages.Select(_ => types[random.Next(types.Length)]).ToList();
            int Counter(CustomerHistoryEventType type) => kinds.Count(kind => kind == type) + random.Next(0, 3);
            var events = ages.Select((age, position) => new CustomerHistoryEvent(kinds[position], RequestedAt.AddMinutes(-age))).ToList();
            var history = new CustomerHistory(Counter(types[0]), Counter(types[1]), Counter(types[3]), Counter(types[2]) + 1, Counter(types[4]), null, events);
            yield return (history, new[] { 0.2m, 0.3m, 0.5m, 0.75m }[random.Next(4)], index);
        }
    }

    private static CustomerHistory Rebuild(CustomerHistory history, IReadOnlyList<CustomerHistoryEvent> events, int extraCompleted = 0) =>
        new(history.CompletedCount + extraCompleted, history.NoShowCount, history.CancelledCount, history.LateCancelledCount, history.PaymentExpiredCount,
            null, events);

    private static async Task<decimal> RateAsync(CustomerHistory history, decimal baseRate)
    {
        var strategy = RiskAdjustedVectorStrategies.Create(Table, RiskAdjustedVectorStrategies.Stub(
            StrategyDecision.Approve(baseRate, ReasonCodes.TierDeposit, [RiskAdjustedVectorStrategies.StubReason])));
        var reservation = DomainTestData.CreateReservation(
            items: [DomainTestData.CreateItem(RequestedAt.AddDays(2))], customer: DomainTestData.CreateMember(CustomerTier.STANDARD, history));
        return (await strategy.EvaluateAsync(reservation, DomainTestData.CreateContext(), CancellationToken.None)).DepositRate
            ?? throw new InvalidOperationException("APPROVED phải có mức cọc.");
    }

    [Fact]
    [Trait("CatalogId", "UT-20")]
    public async Task EvaluateAsync_Grid_ShiftingEveryEventOlderNeverRaisesDeposit()
    {
        var raised = 0;
        foreach (var (history, baseRate, seed) in TimeGrid())
        {
            var rate = await RateAsync(history, baseRate);
            raised += rate > baseRate ? 1 : 0;
            foreach (var days in new[] { 1, 30, 365, 5000 })
            {
                var older = Rebuild(history, history.Events.Select(item => new CustomerHistoryEvent(item.Type, item.OccurredAt.AddDays(-days))).ToList());

                (await RateAsync(older, baseRate)).Should().BeLessThanOrEqualTo(rate, $"điểm {seed}, lùi {days} ngày");
            }

            (await RateAsync(history, baseRate)).Should().Be(rate, $"điểm {seed}: xác định");
        }

        raised.Should().BeGreaterThan(20, "lưới phải có đủ ca bị nâng để tính chất có ý nghĩa");
    }

    [Fact]
    [Trait("CatalogId", "UT-20")]
    public async Task EvaluateAsync_Grid_NewestCompletedEventNeverRaisesDeposit()
    {
        foreach (var (history, baseRate, seed) in TimeGrid())
        {
            var completed = new CustomerHistoryEvent(CustomerHistoryEventType.COMPLETED, RequestedAt.AddMinutes(-1));
            var withCompleted = Rebuild(history, [completed, .. history.Events], extraCompleted: 1);

            (await RateAsync(withCompleted, baseRate)).Should().BeLessThanOrEqualTo(await RateAsync(history, baseRate), $"điểm {seed}");
        }
    }

    /// <summary>
    /// Ngoại lệ đã biết của thuộc tính trên (review T26 I1, giữ quy tắc plan Mục 3.2): danh sách đã đủ 20 (19 <c>COMPLETED</c> gần đây + 1 hủy muộn
    /// 1.000 ngày, bộ đếm hủy muộn 10), chơi thêm một lần đẩy lần hủy muộn ra ngoài ⇒ 10 lần hủy muộn lấy trọng số của sự kiện 19 ngày ⇒ cọc tăng.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "UT-20")]
    public async Task EvaluateAsync_FullListPushOut_RaisesDepositAsKnownLimit()
    {
        var before = Get("time-full-list-push-out-before");
        var after = Get("time-full-list-push-out-after");

        before.History?.Events.Should().HaveCount(CustomerHistory.MaxEvents);
        after.History?.Events.Should().HaveCount(CustomerHistory.MaxEvents);
        after.History?.CompletedCount.Should().Be(before.History?.CompletedCount + 1);
        (await DecideAsync(before)).DepositRate.Should().Be(0.5m);
        (await DecideAsync(after)).DepositRate.Should().Be(0.6109m, "lần hủy muộn bị đẩy ra ngoài danh sách nên mang trọng số của sự kiện 19 ngày");
    }
}
