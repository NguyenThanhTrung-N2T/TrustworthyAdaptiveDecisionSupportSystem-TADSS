using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Abstractions.Persistence;
using TADSS.Application.Common;
using TADSS.Application.Decisions;
using TADSS.Application.Options;
using TADSS.Application.Shadow;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace TADSS.UnitTests.Application.Shadow;

/// <summary>
/// UT-17 (K1): shadow dùng đúng snapshot của request chính — <see cref="ShadowExecutor"/> phân giải strategy shadow từ <c>item.Snapshot</c>
/// (không từ snapshot hiện hành của holder); strategy không có trong snapshot thì bỏ qua và đếm <c>not_in_snapshot</c>, không ném (INV-8);
/// <see cref="ShadowDispatcher"/> kiểm tên strategy shadow với snapshot lúc khởi động.
/// </summary>
public class ShadowSnapshotTests
{
    private const string ShadowName = "ShadowStrategy";

    private static ShadowWorkItem Item(DecisionSnapshot snapshot) =>
        new(
            ContractSamples.DeserializeRequest(ContractSamples.RequestJson),
            DomainTestData.CreateReservation(),
            RequestHash: "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
            NowUtc: new DateTimeOffset(2026, 11, 18, 2, 15, 0, TimeSpan.Zero),
            CorrelationId: "corr-0001",
            Snapshot: snapshot);

    private static ShadowExecutor CreateExecutor(FakeDecisionAuditStore store, TadssMetrics metrics) =>
        new(
            MsOptions.Create(new ShadowOptions { Enabled = true, Strategy = ShadowName }),
            new FakeStrategyPipeline(),
            new DecisionResponseComposer(new DepositCalculator(), new ApprovalWindowPolicy(MsOptions.Create(new ApprovalOptions()))),
            store,
            DomainTestData.StandardCalendar(),
            metrics,
            NullLogger<ShadowExecutor>.Instance);

    /// <summary>Holder đã hoán đổi sang snapshot B nhưng việc shadow mang snapshot A: strategy shadow lấy từ A.</summary>
    [Fact]
    [Trait("CatalogId", "UT-17")]
    public async Task Shadow_SnapshotSwappedBeforeShadowRuns_UsesPrimarySnapshot()
    {
        var snapshotA = TestSnapshots.Fixed(0.4m, strategyName: ShadowName);
        var holder = new DecisionSnapshotHolder(snapshotA);
        var item = Item(holder.Current);
        holder.Swap(TestSnapshots.Fixed(0.9m, strategyName: "KhacHan"));
        using var metrics = new TadssMetrics();
        var store = new FakeDecisionAuditStore();

        await CreateExecutor(store, metrics).ExecuteAsync(item, CancellationToken.None);

        var record = store.Records.Should().ContainSingle().Subject;
        record.Role.Should().Be(ExecutionRole.SHADOW);
        record.StrategyName.Should().Be(ShadowName);
        record.DepositRate.Should().Be(0.4m);
    }

    /// <summary>Strategy shadow không có trong snapshot của request: không ghi bản SHADOW, đếm <c>not_in_snapshot</c>, không ném.</summary>
    [Fact]
    [Trait("CatalogId", "UT-17")]
    public async Task Shadow_StrategyNotInSnapshot_SkipsAndCountsWithoutThrowing()
    {
        using var metrics = new TadssMetrics();
        using var recorder = new MetricRecorder(metrics.Meter);
        var store = new FakeDecisionAuditStore();
        var item = Item(TestSnapshots.Fixed(0.4m, strategyName: "KhacHan"));

        var act = () => CreateExecutor(store, metrics).ExecuteAsync(item, CancellationToken.None);

        await act.Should().NotThrowAsync();
        store.Records.Should().BeEmpty();
        recorder.Sum(TadssMetricNames.ShadowDropped, ("reason", TadssMetricNames.ShadowDropReasonNotInSnapshot)).Should().Be(1);
    }

    /// <summary>Bật shadow mà snapshot lúc khởi động không có strategy shadow: không khởi động, thông báo nêu tên lạ và danh sách hợp lệ.</summary>
    [Fact]
    [Trait("CatalogId", "UT-17")]
    public void Dispatcher_ShadowStrategyMissingFromStartupSnapshot_Throws()
    {
        var holder = new DecisionSnapshotHolder(TestSnapshots.Fixed(0.4m, strategyName: "CoSan"));

        var act = () => new ShadowDispatcher(
            MsOptions.Create(new ShadowOptions { Enabled = true, Strategy = ShadowName }),
            MsOptions.Create(new PolicyOptions()),
            holder,
            new TadssMetrics(),
            NullLogger<ShadowDispatcher>.Instance);

        act.Should().Throw<InvalidOperationException>().WithMessage($"*{ShadowName}*CoSan*");
    }
}
