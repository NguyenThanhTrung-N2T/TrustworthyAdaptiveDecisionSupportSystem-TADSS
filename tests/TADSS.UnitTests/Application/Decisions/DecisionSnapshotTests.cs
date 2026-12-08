using FluentAssertions;
using Microsoft.Extensions.Configuration;
using TADSS.Application.Decisions;
using TADSS.Application.Strategies;
using TADSS.Runtime.Api.Composition;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.UnitTests.Application.Decisions;

/// <summary>
/// UT-17 (K1): snapshot bất biến của runtime — tra strategy theo tên, định tuyến qua hàm truyền lúc dựng, holder hoán đổi nguyên khối,
/// và snapshot legacy (cờ chính sách tắt) tái hiện đúng định tuyến của <c>IStrategyRouter</c> hiện hành.
/// </summary>
public class DecisionSnapshotTests
{
    private static RegisteredStrategy Registered(string name) => new(new CallbackStrategy(0.3m, strategyName: name), "0123456789abcdef");

    /// <summary>Tên strategy không phân biệt hoa thường; tên lạ hoặc rỗng trả <c>false</c>, không ném.</summary>
    [Fact]
    [Trait("CatalogId", "UT-17")]
    public void TryResolve_NameCaseInsensitive_ReturnsRegisteredStrategy()
    {
        var registered = Registered("StrategyA");
        var snapshot = new DecisionSnapshot(
            new Dictionary<string, RegisteredStrategy> { ["StrategyA"] = registered },
            (_, _) => new SnapshotRoute(registered, null, null, null));

        snapshot.TryResolve("strategya", out var found).Should().BeTrue();
        found.Should().BeSameAs(registered);
        snapshot.TryResolve("KhongTonTai", out _).Should().BeFalse();
        snapshot.TryResolve(string.Empty, out _).Should().BeFalse();
        snapshot.Strategies.Should().ContainKey("STRATEGYA");
    }

    /// <summary>Snapshot mang nguyên các trường bộ chính sách được truyền khi dựng và trả đúng kết quả của hàm định tuyến.</summary>
    [Fact]
    [Trait("CatalogId", "UT-17")]
    public void Route_UsesRouteFunctionAndExposesPolicyFields()
    {
        var registered = Registered("StrategyA");
        var policySetId = Guid.NewGuid();
        var expected = new SnapshotRoute(registered, "rule-1", "exp-1", "treatment");
        var snapshot = new DecisionSnapshot(
            new Dictionary<string, RegisteredStrategy> { ["StrategyA"] = registered },
            (_, _) => expected,
            policySetId,
            policySetVersion: "1.2.0",
            policySetContentSha256: "abc",
            routingVersion: "r-7");

        snapshot.Route(DomainTestData.CreateReservation(), DomainTestData.CreateContext()).Should().BeSameAs(expected);
        snapshot.PolicySetId.Should().Be(policySetId);
        snapshot.PolicySetVersion.Should().Be("1.2.0");
        snapshot.PolicySetContentSha256.Should().Be("abc");
        snapshot.RoutingVersion.Should().Be("r-7");
    }

    /// <summary>Holder trả snapshot khởi tạo, và sau <c>Swap</c> trả snapshot mới.</summary>
    [Fact]
    [Trait("CatalogId", "UT-17")]
    public void Holder_Swap_ReplacesCurrentSnapshot()
    {
        var first = TestSnapshots.Fixed(0.5m);
        var second = TestSnapshots.Fixed(0.9m);
        var holder = new DecisionSnapshotHolder(first);

        holder.Current.Should().BeSameAs(first);
        holder.Swap(second);

        holder.Current.Should().BeSameAs(second);
    }

    /// <summary>Snapshot legacy: không có bộ chính sách/thí nghiệm, strategy lấy từ registry, định tuyến lười qua router (đọc bảng hiện hành).</summary>
    [Fact]
    [Trait("CatalogId", "UT-17")]
    public void LegacySnapshot_RoutesThroughRouterLazily_WithoutPolicyProvenance()
    {
        var calendar = DomainTestData.StandardCalendar();
        var defaultStrategy = StrategyRegistrations.CreateDefault(new ConfigurationBuilder().Build(), calendar);
        var router = new FakeStrategyRouter(defaultStrategy, ruleName: "rule-x");

        var snapshot = TestSnapshots.Legacy(router, defaultStrategy);

        router.RouteCount.Should().Be(0, "dựng snapshot không định tuyến; định tuyến chỉ chạy khi có request");
        var route = snapshot.Route(DomainTestData.CreateReservation(), DomainTestData.CreateContext());
        route.Strategy.Should().BeSameAs(defaultStrategy);
        route.RuleName.Should().Be("rule-x");
        route.ExperimentId.Should().BeNull();
        route.Arm.Should().BeNull();
        router.RouteCount.Should().Be(1);
        snapshot.PolicySetId.Should().BeNull();
        snapshot.PolicySetVersion.Should().BeNull();
        snapshot.PolicySetContentSha256.Should().BeNull();
        snapshot.TryResolve(defaultStrategy.Strategy.StrategyName, out _).Should().BeTrue();
    }
}
