using FluentAssertions;
using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using TADSS.Strategies.RiskAdjusted;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Strategies;

/// <summary>
/// UT-20: tính chất của <see cref="RiskAdjustedDecisionStrategy"/> trên một lưới đầu vào sinh tất định (<see cref="Random"/> seed cố định, không
/// thư viện property-based): hai bảng thật của appsettings (<c>smashcourt-v1</c> VND, <c>hotel-v1</c> EUR), nền giả 0 %…100 %, khách thành viên /
/// vãng lai, bộ đếm và ngày đặt trước ngẫu nhiên. Tính chất: không bao giờ thấp hơn nền và giữ trạng thái của nền; tối đa 4 chữ số thập phân;
/// mã lý do <c>RISK_ADJUSTED_DEPOSIT</c> và <c>riskAssessment</c> có khi và chỉ khi cọc cao hơn nền; thêm một thiệt hại (k + 1, n + 1) hoặc đổi
/// một lần chơi đủ thành thiệt hại (k + 1, n giữ) không làm giảm cọc; thêm một lần chơi đủ (n + 1) không làm tăng cọc; gọi lại cho đúng kết quả cũ; nền không
/// <c>APPROVED</c> trả nguyên. Thuộc tính theo thời gian ("đẩy sự kiện lùi xa hơn không tăng cọc") thuộc T26; định tuyến <c>HasAdverseHistory</c>
/// (khớp / không khớp / vãng lai / bộ đếm tùy chọn, validator, <c>Signature</c>) ở <c>AdverseHistoryRoutingTests</c> và <c>StrategyRoutingOptionsValidatorTests</c>.
/// </summary>
public class RiskAdjustedDecisionStrategyPropertyTests
{
    private const int Seed = 20261213;
    private const int GridSize = 400;
    private static readonly decimal[] BaseRates = [0m, 0.2m, 0.3m, 0.4m, 0.5m, 0.75m, 1m];
    private static readonly int[] LeadMinutes = [-60, 0, 2 * 1440, 8 * 1440 - 1, 8 * 1440, 45 * 1440, 100 * 1440, 200 * 1440];
    private static readonly (string Table, string Currency)[] Tables = [("smashcourt-v1", "VND"), ("hotel-v1", "EUR")];

    private sealed record GridPoint(string Table, string Currency, decimal BaseRate, bool Guest, int LeadMinutes, int[] Counters)
    {
        // Counters: Completed, NoShow, Cancelled, LateCancelled, PaymentExpired
        public CustomerHistory History(int extraCompleted = 0, int extraLoss = 0)
        {
            var c = (int[])Counters.Clone();
            c[0] += extraCompleted;
            if (Table == "hotel-v1")
            {
                c[2] += extraLoss;
            }
            else
            {
                c[c[0] % 2 == 0 ? 1 : 3] += extraLoss;
            }

            return new CustomerHistory(c[0], c[1], c[2], c[3], c[4], null);
        }
    }

    private static List<GridPoint> Grid()
    {
        var random = new Random(Seed);
        return Enumerable.Range(0, GridSize).Select(index =>
        {
            var (table, currency) = Tables[index % Tables.Length];
            int[] counters = [random.Next(0, 41), random.Next(0, 4), random.Next(0, 5), random.Next(0, 7), random.Next(0, 7)];
            return new GridPoint(table, currency, BaseRates[random.Next(BaseRates.Length)], random.Next(10) == 0,
                LeadMinutes[random.Next(LeadMinutes.Length)], counters);
        }).ToList();
    }

    private static Reservation ReservationFor(GridPoint point, CustomerHistory history)
    {
        var customer = point.Guest ? DomainTestData.CreateGuest(history) : DomainTestData.CreateMember(CustomerTier.STANDARD, history);
        var start = RiskAdjustedVectors.Document.RequestedAt.AddMinutes(point.LeadMinutes);
        return DomainTestData.CreateReservation(items: [DomainTestData.CreateItem(start)], customer: customer, totalPrice: 228_000m, currency: point.Currency);
    }

    private static RiskAdjustedDecisionStrategy StrategyFor(GridPoint point, StrategyDecision? baseDecision = null) =>
        RiskAdjustedVectorStrategies.Create(point.Table, RiskAdjustedVectorStrategies.Stub(
            baseDecision ?? StrategyDecision.Approve(point.BaseRate, ReasonCodes.TierDeposit, [RiskAdjustedVectorStrategies.StubReason])));

    private static async Task<decimal> RateAsync(RiskAdjustedDecisionStrategy strategy, GridPoint point, CustomerHistory history) =>
        (await DecideAsync(strategy, point, history)).DepositRate ?? throw new InvalidOperationException("APPROVED phải có mức cọc.");

    private static async Task<StrategyDecision> DecideAsync(RiskAdjustedDecisionStrategy strategy, GridPoint point, CustomerHistory history)
    {
        var decision = await strategy.EvaluateAsync(ReservationFor(point, history), DomainTestData.CreateContext(), CancellationToken.None);
        decision.Status.Should().Be(DecisionStatus.APPROVED);
        return decision;
    }

    [Fact]
    [Trait("CatalogId", "UT-20")]
    public async Task EvaluateAsync_Grid_NeverBelowBaseKeepsStatusAndFourDecimals()
    {
        var raised = 0;
        var rHi = RiskAdjustedVectorStrategies.AppsettingsOptions.RHi;
        foreach (var point in Grid())
        {
            var decision = await DecideAsync(StrategyFor(point), point, point.History());
            var rate = decision.DepositRate ?? throw new InvalidOperationException("APPROVED phải có mức cọc.");
            var isRaised = rate > point.BaseRate;

            rate.Should().BeGreaterThanOrEqualTo(point.BaseRate, "{0}", point);
            rate.Should().BeLessThanOrEqualTo(Math.Max(point.BaseRate, rHi), "không vượt max(nền, RHi): {0}", point);
            decimal.Round(rate, 4).Should().Be(rate, "{0}", point);
            (decision.ReasonCode == RiskAdjustedDecisionStrategy.RiskAdjustedDepositReasonCode).Should().Be(isRaised, "mã lý do nâng ⇔ cọc > nền: {0}", point);
            (decision.RiskAssessment is not null).Should().Be(isRaised, "riskAssessment ⇔ cọc > nền: {0}", point);
            raised += isRaised ? 1 : 0;
        }

        raised.Should().BeGreaterThan(GridSize / 4, "lưới phải có đủ ca bị nâng để tính chất có nghĩa");
    }

    [Fact]
    [Trait("CatalogId", "UT-20")]
    public async Task EvaluateAsync_Grid_OneMoreAdverseEventNeverLowersDeposit()
    {
        var increased = 0;
        foreach (var point in Grid())
        {
            var strategy = StrategyFor(point);
            var before = await RateAsync(strategy, point, point.History());
            var after = await RateAsync(strategy, point, point.History(extraLoss: 1));

            after.Should().BeGreaterThanOrEqualTo(before, "{0}", point);
            increased += after > before ? 1 : 0;
        }

        increased.Should().BeGreaterThan(0);
    }

    [Fact]
    [Trait("CatalogId", "UT-20")]
    public async Task EvaluateAsync_Grid_CompletionTurnedIntoAdverseEventNeverLowersDeposit()
    {
        var increased = 0;
        foreach (var point in Grid().Where(point => point.Counters[0] > 0))
        {
            var strategy = StrategyFor(point);
            var before = await RateAsync(strategy, point, point.History());
            var after = await RateAsync(strategy, point, point.History(extraCompleted: -1, extraLoss: 1));

            after.Should().BeGreaterThanOrEqualTo(before, "n giữ, k + 1: {0}", point);
            increased += after > before ? 1 : 0;
        }

        increased.Should().BeGreaterThan(0);
    }

    [Fact]
    [Trait("CatalogId", "UT-20")]
    public async Task EvaluateAsync_Grid_OneMoreCompletionNeverRaisesDeposit()
    {
        var decreased = 0;
        foreach (var point in Grid())
        {
            var strategy = StrategyFor(point);
            var before = await RateAsync(strategy, point, point.History());
            var after = await RateAsync(strategy, point, point.History(extraCompleted: 1));

            after.Should().BeLessThanOrEqualTo(before, "{0}", point);
            decreased += after < before ? 1 : 0;
        }

        decreased.Should().BeGreaterThan(0);
    }

    [Fact]
    [Trait("CatalogId", "UT-20")]
    public async Task EvaluateAsync_Grid_IsDeterministic()
    {
        foreach (var point in Grid().Take(100))
        {
            var reservation = ReservationFor(point, point.History());
            var first = await StrategyFor(point).EvaluateAsync(reservation, DomainTestData.CreateContext(), CancellationToken.None);
            var second = await StrategyFor(point).EvaluateAsync(reservation, DomainTestData.CreateContext(), CancellationToken.None);

            second.DepositRate.Should().Be(first.DepositRate);
            second.ReasonCode.Should().Be(first.ReasonCode);
            second.Reasons.Should().Equal(first.Reasons);
            second.RiskAssessment.Should().BeEquivalentTo(first.RiskAssessment);
        }
    }

    [Fact]
    [Trait("CatalogId", "UT-20")]
    public async Task EvaluateAsync_Grid_NonApprovedBaseIsReturnedUnchanged()
    {
        foreach (var point in Grid().Take(100))
        {
            StrategyDecision[] bases =
            [
                StrategyDecision.Reject("REPEATED_PAYMENT_EXPIRY", ["từ chối"]),
                StrategyDecision.RequireApproval(ReasonCodes.HighValueReview, ["cần duyệt"]),
            ];
            foreach (var baseDecision in bases)
            {
                var decision = await StrategyFor(point, baseDecision)
                    .EvaluateAsync(ReservationFor(point, point.History()), DomainTestData.CreateContext(), CancellationToken.None);

                decision.Should().BeSameAs(baseDecision, "{0}", point);
            }
        }
    }
}
