using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Interfaces;

namespace TADSS.UnitTests.TestDoubles;

/// <summary>
/// Strategy giả viết tay trả một tỷ lệ cọc cố định (<c>APPROVED</c>) và gọi <c>onEvaluate</c> ngay trước khi trả, để test
/// chen một việc vào giữa lúc đánh giá (VD hoán đổi snapshot khi request đang chạy). Cache tắt nên mọi lần gọi đều chạy strategy.
/// </summary>
internal sealed class CallbackStrategy : IReservationDecisionStrategy
{
    private readonly decimal _rate;
    private readonly Action? _onEvaluate;
    private int _invocationCount;

    public CallbackStrategy(decimal rate, Action? onEvaluate = null, string strategyName = "CallbackStrategy")
    {
        _rate = rate;
        _onEvaluate = onEvaluate;
        StrategyName = strategyName;
    }

    public string StrategyName { get; }

    public string StrategyVersion => "1.0.0";

    public StrategyCachePolicy CachePolicy => StrategyCachePolicy.Disabled;

    /// <summary>Số lần <see cref="EvaluateAsync"/> đã được gọi.</summary>
    public int InvocationCount => Volatile.Read(ref _invocationCount);

    public Task<StrategyDecision> EvaluateAsync(Reservation reservation, DecisionContext context, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _invocationCount);
        _onEvaluate?.Invoke();
        return Task.FromResult(StrategyDecision.Approve(_rate, ReasonCodes.TierDeposit, ["Tỷ lệ cố định của test."]));
    }
}
