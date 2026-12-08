using FluentAssertions;
using Shared.DecisionContractSDK.Decisions;
using TADSS.Application.Policies;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.UnitTests.Application.Policies;

/// <summary>
/// UT-16: bộ chính sách đi kèm image (<c>src/TADSS.Runtime.Api/policies/</c>) nạp được qua <see cref="PolicySnapshotLoader"/> thật và định tuyến đúng:
/// đơn VND vào <c>smashcourt-default</c>, đơn tiền tệ khác (EUR) vào strategy C# <c>DefaultDecisionStrategy</c> theo luật <c>other-currency</c> của <c>routing.json</c>.
/// </summary>
public class PolicySnapshotLoaderShippedSetTests
{
    private static readonly DecisionContext Context =
        DomainTestData.CreateContext();

    /// <summary>Bộ đi kèm image được kích hoạt, mang cả hai chính sách và hai strategy C#.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ShippedSet_Activates()
    {
        using var harness = new PolicyLoaderHarness(PolicySourceFactory.Shipped());

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Activated);
        harness.Holder.Current.Strategies.Keys.Should().BeEquivalentTo(
            ["smashcourt-default", "smashcourt-mock", PolicyLoaderHarness.DefaultCSharp, PolicyLoaderHarness.MockCSharp]);
    }

    /// <summary>Đơn VND đi vào chính sách mặc định của bộ; đơn EUR đi vào strategy C# <c>DefaultDecisionStrategy</c> với tên luật nêu trong <c>routing.json</c>.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task Route_ShippedSet_VndToPolicyAndEurToCSharpDefault()
    {
        using var harness = new PolicyLoaderHarness(PolicySourceFactory.Shipped());
        await harness.Loader.LoadAsync(CancellationToken.None);
        var snapshot = harness.Holder.Current;

        var vnd = snapshot.Route(DomainTestData.CreateReservation(currency: "VND"), Context);
        var eur = snapshot.Route(DomainTestData.CreateReservation(currency: "EUR"), Context);

        vnd.Strategy.Strategy.StrategyName.Should().Be("smashcourt-default");
        vnd.RuleName.Should().BeNull();
        eur.Strategy.Strategy.StrategyName.Should().Be(PolicyLoaderHarness.DefaultCSharp);
        eur.RuleName.Should().Be("other-currency");
    }
}
