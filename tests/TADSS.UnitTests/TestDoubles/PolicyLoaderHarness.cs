using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using TADSS.Application.Abstractions.Persistence;
using TADSS.Application.Common;
using TADSS.Application.Decisions;
using TADSS.Application.Options;
using TADSS.Application.Policies;
using TADSS.Application.Strategies;
using TADSS.Policy.Sets;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace TADSS.UnitTests.TestDoubles;

/// <summary>
/// Dựng <see cref="PolicySnapshotLoader"/> thật trên reader/store giả cho test UT-16: holder bắt đầu bằng snapshot legacy của hai strategy C#
/// <c>DefaultDecisionStrategy</c> và <c>MockAlternativeDecisionStrategy</c> (giống runtime khi cờ chính sách bật nhưng chưa nạp), kho chính sách là
/// scoped (đếm số scope được tạo) để chứng minh loader không giữ DbContext scoped trong singleton.
/// </summary>
internal sealed class PolicyLoaderHarness : IDisposable
{
    public const string DefaultCSharp = "DefaultDecisionStrategy";
    public const string MockCSharp = "MockAlternativeDecisionStrategy";

    private readonly ServiceProvider _services;
    private int _storeScopesCreated;

    public PolicyLoaderHarness(PolicySource source, PolicyOptions? options = null)
    {
        Reader = new FakePolicySourceReader(source);
        var csharp = new[] { Strategy(DefaultCSharp), Strategy(MockCSharp) };
        Registry = new StrategyRegistry(csharp, NullLogger<StrategyRegistry>.Instance);
        LegacySnapshot = TestSnapshots.Legacy(new FakeStrategyRouter(csharp[0]), csharp);
        Holder = new DecisionSnapshotHolder(LegacySnapshot);
        _services = new ServiceCollection()
            .AddScoped<IPolicySetStore>(_ =>
            {
                Interlocked.Increment(ref _storeScopesCreated);
                return Store;
            })
            .BuildServiceProvider();
        Loader = new PolicySnapshotLoader(
            Reader,
            Registry,
            Holder,
            _services.GetRequiredService<IServiceScopeFactory>(),
            MsOptions.Create(options ?? new PolicyOptions { Enabled = true }),
            Metrics,
            new FakeTimeProvider(new DateTimeOffset(2026, 12, 7, 3, 0, 0, TimeSpan.Zero)),
            Logger);
    }

    public FakePolicySourceReader Reader { get; }

    public FakePolicySetStore Store { get; } = new();

    public TadssMetrics Metrics { get; } = new();

    public CapturingLogger<PolicySnapshotLoader> Logger { get; } = new();

    public StrategyRegistry Registry { get; }

    public DecisionSnapshot LegacySnapshot { get; }

    public DecisionSnapshotHolder Holder { get; }

    public PolicySnapshotLoader Loader { get; }

    /// <summary>Số lần loader mở scope DI để lấy kho chính sách.</summary>
    public int StoreScopesCreated => Volatile.Read(ref _storeScopesCreated);

    public void Dispose()
    {
        _services.Dispose();
        Metrics.Dispose();
    }

    private static RegisteredStrategy Strategy(string name) =>
        new(new DelegateStrategy((_, _, _) => throw new NotSupportedException(), strategyName: name), "0123456789abcdef");
}
