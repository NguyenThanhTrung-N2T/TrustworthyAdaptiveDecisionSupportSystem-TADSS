using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using TADSS.Application.Common;
using TADSS.Application.Decisions;
using TADSS.Application.Options;
using TADSS.Application.Shadow;
using TADSS.UnitTests.TestData;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace TADSS.UnitTests.TestDoubles;

/// <summary>
/// Dựng <see cref="DecisionService"/> thật trên store audit trong bộ nhớ (có ràng buộc idempotency), pipeline chạy thẳng strategy,
/// cache giả và đồng hồ giả, chỉ khác nhau ở nguồn snapshot — để test K1 (snapshot một lần mỗi request).
/// </summary>
internal static class DecisionServiceFactory
{
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 2, 15, 0, TimeSpan.Zero);

    /// <summary>Dựng service dùng <paramref name="snapshots"/>; <paramref name="store"/> và <paramref name="shadow"/> để test đọc lại kết quả.</summary>
    public static DecisionService Create(
        IDecisionSnapshotProvider snapshots,
        FakeDecisionAuditStore? store = null,
        IShadowDispatcher? shadow = null) =>
        new(
            store ?? new FakeDecisionAuditStore(),
            snapshots,
            new StrategyEvaluator(new FakeStrategyPipeline(), new FakeStrategyDecisionCache(), new FakeTimeProvider(Now), NullLogger<StrategyEvaluator>.Instance),
            new ItemDurationPolicy(MsOptions.Create(new ValidationOptions())),
            new DecisionResponseComposer(new DepositCalculator(), new ApprovalWindowPolicy(MsOptions.Create(new ApprovalOptions()))),
            shadow ?? new FakeShadowDispatcher(),
            new TadssMetrics(),
            DomainTestData.StandardCalendar(),
            new FakeTimeProvider(Now),
            NullLogger<DecisionService>.Instance);
}
