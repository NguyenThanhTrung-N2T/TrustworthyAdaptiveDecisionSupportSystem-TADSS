using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using Shared.DecisionContractSDK.Interfaces;
using TADSS.Strategies.Default;
using TADSS.Strategies.MockAlternative;
using TADSS.UnitTests.TestData;
using Xunit;
using static TADSS.UnitTests.TestData.RiskAdjustedVectors;

namespace TADSS.UnitTests.Strategies;

/// <summary>
/// UT-21, so sánh ba strategy trên cùng đầu vào (Epic 6D-C, P6-95): <c>Default</c> (cấu hình deploy), <c>MockAlternative</c> (mặc định) và
/// <c>RiskAdjusted</c> (nền là chính Default) chạy trên mọi ca của hai file vector (1.576 hồ sơ khách) × ba khung giờ. Test khóa hai điều: RiskAdjusted
/// không bao giờ thấp hơn hay đổi trạng thái so với Default (G-A), và bảng so sánh sinh ra là hàm thuần của đầu vào. Đặt biến môi trường
/// <c>TADSS_STRATEGY_COMPARISON_OUT</c> thì ghi thêm bảng JSON để rút luật định tuyến (<c>perf/evidence/6D-C-20261216</c>).
/// </summary>
public class StrategyComparisonTests
{
    private const string OutputVariable = "TADSS_STRATEGY_COMPARISON_OUT";
    private static readonly TimeSpan Offset = TimeSpan.FromHours(7);

    private static readonly (string Name, DateTimeOffset Start)[] Slots =
    [
        ("weekday-offpeak", new DateTimeOffset(2026, 11, 18, 10, 0, 0, Offset)),
        ("weekday-peak", new DateTimeOffset(2026, 11, 18, 19, 0, 0, Offset)),
        ("weekend-peak", new DateTimeOffset(2026, 11, 21, 10, 0, 0, Offset)),
    ];

    private static readonly string[] Strategies = ["Default", "MockAlternative", "RiskAdjusted"];

    [Fact]
    [Trait("CatalogId", "UT-21")]
    public async Task RiskAdjusted_OnEveryVectorAndSlot_IsNeverLowerAndNeverChangesStatusComparedWithDefault()
    {
        var rows = await RunAsync();

        rows.Should().NotBeEmpty();
        rows.Should().OnlyContain(row => row.Decisions["RiskAdjusted"].Status == row.Decisions["Default"].Status);
        rows.Should().OnlyContain(row => (row.Decisions["RiskAdjusted"].Rate ?? 0m) >= (row.Decisions["Default"].Rate ?? 0m));
    }

    [Fact]
    [Trait("CatalogId", "UT-21")]
    public async Task Comparison_RunTwice_GivesIdenticalTable()
    {
        var first = Summarize(await RunAsync());
        var second = Summarize(await RunAsync());

        JsonSerializer.Serialize(first).Should().Be(JsonSerializer.Serialize(second));
    }

    [Fact]
    [Trait("CatalogId", "UT-21")]
    public async Task Comparison_WhenOutputVariableIsSet_WritesTheTable()
    {
        var path = Environment.GetEnvironmentVariable(OutputVariable);
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var table = Summarize(await RunAsync());
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(table, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static async Task<List<Row>> RunAsync()
    {
        var defaults = new DefaultDecisionStrategy(DefaultDecisionStrategyOffPeakDiscountTests.DeployOptions());
        var mock = new MockAlternativeDecisionStrategy(new MockAlternativeStrategyOptions());
        var rows = new List<Row>();
        foreach (var file in new[] { ReplayFile, SampledFile })
        {
            foreach (var vector in Of(file).Cases.Where(vector => vector.Table == "smashcourt-v1"))
            {
                var risk = RiskAdjustedVectorStrategies.Create(vector, defaults);
                var strategies = new Dictionary<string, IReservationDecisionStrategy> { ["Default"] = defaults, ["MockAlternative"] = mock, ["RiskAdjusted"] = risk };
                foreach (var (slot, start) in Slots)
                {
                    var reservation = Reservation(vector, start);
                    var context = DomainTestData.CreateContext(vector.RequestedAt.ToUniversalTime());
                    var decisions = new Dictionary<string, Outcome>();
                    foreach (var name in Strategies)
                    {
                        var decision = await strategies[name].EvaluateAsync(reservation, context, CancellationToken.None);
                        decisions[name] = new Outcome(decision.Status, decision.DepositRate);
                    }

                    rows.Add(new Row(Class(vector), vector.Tier.ToString(), slot, decisions));
                }
            }
        }

        return rows;
    }

    private static Reservation Reservation(RiskVector vector, DateTimeOffset start)
    {
        var history = vector.History;
        var customer = vector.Guest ? DomainTestData.CreateGuest(history) : DomainTestData.CreateMember(vector.Tier, history);
        return DomainTestData.CreateReservation(items: [DomainTestData.CreateItem(start)], customer: customer, totalPrice: vector.TotalPrice, currency: vector.Currency);
    }

    /// <summary>Nhóm theo thiệt hại của bảng SmashCourt: không đến + hủy sát giờ (P6-80).</summary>
    private static string Class(RiskVector vector) => ((vector.History?.NoShowCount ?? 0) + (vector.History?.LateCancelledCount ?? 0)) switch
    {
        0 => "clean",
        < 3 => "adverse-1-2",
        _ => "adverse-3+",
    };

    private static Dictionary<string, Dictionary<string, Cell>> Summarize(List<Row> rows)
    {
        var table = new Dictionary<string, Dictionary<string, Cell>>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            foreach (var key in new[] { "all", $"class={row.Class}", $"tier={row.Tier}", $"slot={row.Slot}", $"class={row.Class}|slot={row.Slot}" })
            {
                if (!table.TryGetValue(key, out var cells))
                {
                    table[key] = cells = Strategies.ToDictionary(name => name, _ => new Cell(), StringComparer.Ordinal);
                }

                foreach (var name in Strategies)
                {
                    cells[name].Add(row.Decisions[name], row.Decisions["Default"]);
                }
            }
        }

        return table;
    }

    private sealed record Outcome(DecisionStatus Status, decimal? Rate);

    private sealed record Row(string Class, string Tier, string Slot, Dictionary<string, Outcome> Decisions);

    /// <summary>Gộp một strategy trong một nhóm: số đơn, trạng thái, mức cọc trung bình (APPROVED) và so với Default.</summary>
    private sealed class Cell
    {
        private decimal _rateSum;

        public int N { get; private set; }

        public int Approved { get; private set; }

        public int NeedApproval { get; private set; }

        public int Rejected { get; private set; }

        public string MeanRate => Approved == 0 ? "" : (_rateSum / Approved).ToString("0.0000", CultureInfo.InvariantCulture);

        public int HigherThanDefault { get; private set; }

        public int EqualToDefault { get; private set; }

        public int LowerThanDefault { get; private set; }

        public int StatusDiffersFromDefault { get; private set; }

        public void Add(Outcome outcome, Outcome reference)
        {
            N++;
            switch (outcome.Status)
            {
                case DecisionStatus.APPROVED:
                    Approved++;
                    _rateSum += outcome.Rate ?? 0m;
                    break;
                case DecisionStatus.NEED_APPROVAL:
                    NeedApproval++;
                    break;
                default:
                    Rejected++;
                    break;
            }

            if (outcome.Status != reference.Status)
            {
                StatusDiffersFromDefault++;
                return;
            }

            var delta = (outcome.Rate ?? 0m) - (reference.Rate ?? 0m);
            if (delta > 0m)
            {
                HigherThanDefault++;
            }
            else if (delta < 0m)
            {
                LowerThanDefault++;
            }
            else
            {
                EqualToDefault++;
            }
        }
    }
}
