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
/// UT-19 (bổ sung từ MT-02, T14): biên hợp lệ của tham số và bảng (PLo = 0, PHi = RHi = 1, tiền tệ <c>AAA</c> / <c>ZZZ</c>), các lỗi mà bộ kiểm cũ chưa chạm
/// (MCustomer = 0, ActiveTable để mặc định, tiền tệ lẫn chữ thường, một bộ đếm lạ lẫn trong bộ đếm hợp lệ, ô Days0To7 / Days91To180 sai); <see cref="RiskTable"/>
/// tự kiểm cấu hình, chuẩn hóa thứ tự bộ đếm, SHA-256 phủ <c>ExposureCounters</c>, chặn chỉ số ô; bảng dùng bộ đếm ngoài miền SmashCourt
/// (<c>PaymentExpired</c>, <c>Completed</c> là thiệt hại) đếm và ghi lý do đúng; <see cref="RiskScorer"/> kiểm tham số và <c>0 ≤ k ≤ n</c>.
/// </summary>
public class RiskTableValidationTests
{
    private static RiskCellOptions Cell(int n, int k) => new() { N = n, K = k };

    private static RiskLeadTimeCellsOptions Cells(RiskCellOptions? days0To7 = null, RiskCellOptions? days91To180 = null) => new()
    {
        Days0To7 = days0To7 ?? Cell(0, 0),
        Days8To30 = Cell(0, 0),
        Days31To90 = Cell(0, 0),
        Days91To180 = days91To180 ?? Cell(0, 0),
    };

    private static RiskTableOptions Table(
        string currency = "VND", List<string>? loss = null, List<string>? exposure = null, RiskLeadTimeCellsOptions? cells = null) => new()
    {
        Currency = currency,
        LossCounters = loss ?? ["NoShow", "LateCancelled"],
        ExposureCounters = exposure ?? ["Completed", "NoShow", "Cancelled", "LateCancelled"],
        Root = Cell(100, 25),
        LeadTimeCells = cells ?? Cells(),
    };

    private static RiskAdjustedStrategyOptions Options(
        decimal pLo = 0.1m, decimal pHi = 0.4m, decimal rHi = 0.8m, decimal mCustomer = 5m, RiskTableOptions? table = null) => new()
    {
        ActiveTable = "t", PLo = pLo, PHi = pHi, RLo = 0.2m, RHi = rHi, M = 20m, MCustomer = mCustomer, HalfLifeDays = 180,
        Tables = new Dictionary<string, RiskTableOptions>(StringComparer.OrdinalIgnoreCase) { ["t"] = table ?? Table() },
    };

    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void Validate_BoundaryValues_DoNotThrow()
    {
        FluentActions.Invoking(() => Options(pLo: 0m).Validate()).Should().NotThrow("PLo = 0 nằm trong [0, 1]");
        FluentActions.Invoking(() => Options(pHi: 1m).Validate()).Should().NotThrow("PHi = 1 nằm trong [0, 1]");
        FluentActions.Invoking(() => Options(rHi: 1m).Validate()).Should().NotThrow("RHi = 1 nằm trong [0, 1]");
        FluentActions.Invoking(() => Options(table: Table(currency: "AAA")).Validate()).Should().NotThrow();
        FluentActions.Invoking(() => Options(table: Table(currency: "ZZZ")).Validate()).Should().NotThrow();
    }

    private static readonly Dictionary<string, (Func<RiskAdjustedStrategyOptions> Build, string Message)> InvalidCases = new()
    {
        ["MCustomer = 0"] = (() => Options(mCustomer: 0m), "M và MCustomer phải > 0.*(Parameter 'MCustomer')"),
        ["ActiveTable mặc định"] = (() => new RiskAdjustedStrategyOptions { Tables = Options().Tables }, "*ActiveTable không được rỗng*"),
        ["Currency lẫn chữ thường"] = (() => Options(table: Table(currency: "USd")), "*Tables:t:Currency*"),
        ["Bộ đếm lạ lẫn bộ đếm đúng"] = (() => Options(table: Table(loss: ["NoShow", "Refunded"])),
            "*Tables:t:LossCounters chỉ được chứa bộ đếm trong: Completed, NoShow, Cancelled, LateCancelled, PaymentExpired.*"),
        ["Ô Days0To7 âm"] = (() => Options(table: Table(cells: Cells(days0To7: Cell(-1, 0)))), "*Tables:t:LeadTimeCells:Days0To7: N và K phải ≥ 0*"),
        ["Ô Days91To180 âm"] = (() => Options(table: Table(cells: Cells(days91To180: Cell(0, -1)))), "*Tables:t:LeadTimeCells:Days91To180: N và K phải ≥ 0*"),
    };

    public static TheoryData<string> InvalidCaseNames
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var name in InvalidCases.Keys)
            {
                data.Add(name);
            }

            return data;
        }
    }

    [Theory]
    [Trait("CatalogId", "UT-19")]
    [MemberData(nameof(InvalidCaseNames))]
    public void Validate_InvalidOption_ThrowsNamingKey(string name)
    {
        var (build, message) = InvalidCases[name];

        FluentActions.Invoking(() => build().Validate()).Should().Throw<ArgumentException>().WithMessage(message);
    }

    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void Constructor_InvalidIdOrTable_Throws()
    {
        FluentActions.Invoking(() => new RiskTable(" ", Table())).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new RiskTable("t", Table(currency: "vnd"))).Should().Throw<ArgumentException>().WithMessage("*Tables:t:Currency*");
        FluentActions.Invoking(() => new RiskScorer(Options(pLo: -0.1m))).Should().Throw<ArgumentException>().WithMessage("*PLo phải trong [0, 1]*");
    }

    [Theory]
    [Trait("CatalogId", "UT-19")]
    [InlineData(-1)]
    [InlineData(4)]
    public void LeadTimeCell_IndexOutOfRange_ThrowsArgumentOutOfRange(int index)
    {
        var table = new RiskTable("t", Table());

        FluentActions.Invoking(() => table.LeadTimeCell(index)).Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName("index");
    }

    /// <summary>Bộ đếm được chuẩn hóa về tên chuẩn (cấu hình không phân biệt hoa thường) và sắp theo thứ tự ordinal: thứ tự khai báo không có nghĩa.</summary>
    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void Constructor_Counters_CanonicalNamesInOrdinalOrder()
    {
        var table = new RiskTable("t", Table(loss: ["noshow", "LateCancelled"], exposure: ["NoShow", "completed", "LateCancelled", "Cancelled"]));

        table.LossCounters.Should().Equal("LateCancelled", "NoShow");
        table.ExposureCounters.Should().Equal("Cancelled", "Completed", "LateCancelled", "NoShow");
    }

    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void ContentSha256_ExposureCountersChanged_Changes()
    {
        var baseline = new RiskTable("t", Table()).ContentSha256;
        var changed = new RiskTable("t", Table(exposure: ["Completed", "NoShow", "LateCancelled"])).ContentSha256;

        changed.Should().NotBe(baseline);
    }

    /// <summary>Bảng của miền khác có thể coi <c>PaymentExpired</c> hay <c>Completed</c> là thiệt hại: đếm k, nhận loại sự kiện và ghi dòng "lần … gần nhất" đúng tên.</summary>
    [Theory]
    [Trait("CatalogId", "UT-18")]
    [InlineData("PaymentExpired", CustomerHistoryEventType.PAYMENT_EXPIRED, "hết hạn thanh toán")]
    [InlineData("Completed", CustomerHistoryEventType.COMPLETED, "đến chơi")]
    public async Task EvaluateAsync_OtherLossCounter_CountsAndNamesEvent(string counter, CustomerHistoryEventType type, string label)
    {
        var table = Table(loss: [counter], exposure: ["Completed", "PaymentExpired"]);
        var history = new CustomerHistory(
            completedCount: 1,
            noShowCount: 0,
            cancelledCount: 0,
            lateCancelledCount: 0,
            paymentExpiredCount: 1,
            lastCompletedAt: null,
            events: [new CustomerHistoryEvent(type, DomainTestData.RequestedAt.AddDays(-10))]);
        var strategy = new RiskAdjustedDecisionStrategy(
            Options(table: table),
            RiskAdjustedVectorStrategies.Stub(StrategyDecision.Approve(0.5m, ReasonCodes.TierDeposit, [RiskAdjustedVectorStrategies.StubReason])),
            noShowReviewThreshold: 2,
            paymentExpiryRejectThreshold: 5);

        var decision = await strategy.EvaluateAsync(
            DomainTestData.CreateReservation(customer: DomainTestData.CreateMember(CustomerTier.STANDARD, history)), DomainTestData.CreateContext(), CancellationToken.None);

        strategy.Table.AdverseCount(history).Should().Be(1);
        strategy.Table.IsLoss(type).Should().BeTrue();
        decision.Reasons.Should().Contain($"Lần {label} gần nhất cách đây 10 ngày; từ đó đã đến chơi đầy đủ 0 lần.");
    }

    [Theory]
    [Trait("CatalogId", "UT-18")]
    [InlineData(-1)]
    [InlineData(3)]
    public void CustomerProbability_AdverseOutsideZeroToSettled_Throws(int adverse)
    {
        var scorer = new RiskScorer(Options());

        FluentActions.Invoking(() => scorer.CustomerProbability(0.25m, settled: 2m, adverse: adverse))
            .Should().ThrowExactly<ArgumentOutOfRangeException>().WithMessage("Cần 0 ≤ k ≤ n.*").WithParameterName("adverse");
    }
}
