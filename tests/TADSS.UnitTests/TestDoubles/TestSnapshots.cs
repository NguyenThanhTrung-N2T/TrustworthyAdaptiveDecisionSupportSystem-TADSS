using Microsoft.Extensions.Logging.Abstractions;
using TADSS.Application.Decisions;
using TADSS.Application.Routing;
using TADSS.Application.Strategies;

namespace TADSS.UnitTests.TestDoubles;

/// <summary>
/// Dựng <see cref="DecisionSnapshot"/> cho test: snapshot legacy từ registry/router, hoặc snapshot một strategy cố định
/// (tỷ lệ cọc cho trước) với các cột nguồn gốc tùy chọn.
/// </summary>
internal static class TestSnapshots
{
    /// <summary>Snapshot legacy (cách dựng của runtime khi cờ chính sách tắt) từ <paramref name="strategies"/> và <paramref name="router"/>.</summary>
    public static DecisionSnapshot Legacy(IStrategyRouter router, params RegisteredStrategy[] strategies) =>
        LegacySnapshotFactory.Create(new StrategyRegistry(strategies, NullLogger<StrategyRegistry>.Instance), router);

    /// <summary>Snapshot mà mọi request đều được định tuyến tới một strategy trả tỷ lệ <paramref name="rate"/>.</summary>
    public static DecisionSnapshot Fixed(
        decimal rate,
        Action? onEvaluate = null,
        Guid? policySetId = null,
        string? experimentId = null,
        string? arm = null,
        string strategyName = "CallbackStrategy")
    {
        var registered = new RegisteredStrategy(new CallbackStrategy(rate, onEvaluate, strategyName), "0123456789abcdef");
        return new DecisionSnapshot(
            new Dictionary<string, RegisteredStrategy> { [strategyName] = registered },
            (_, _) => new SnapshotRoute(registered, RuleName: null, experimentId, arm),
            policySetId);
    }
}
