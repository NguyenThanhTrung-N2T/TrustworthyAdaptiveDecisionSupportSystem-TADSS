using FluentAssertions;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using TADSS.Application.Routing;
using TADSS.Policy.Facts;
using TADSS.Policy.Routing;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Application.Routing;

/// <summary>
/// UT-16 (K8): <see cref="PolicyRoutingTable"/> chọn strategy theo thứ tự thí nghiệm, luật đầu tiên khớp, mặc định; chia nhánh
/// theo ô băm HMAC của khách hoặc mã đơn; tên strategy lạ làm bảng không dựng được; đơn khác tiền tệ đi vào strategy C#.
/// </summary>
public class PolicyRoutingTableTests
{
    private static readonly byte[] Secret = "routing-test-secret"u8.ToArray();
    private static readonly DecisionContext Context = DomainTestData.CreateContext();

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_FirstMatchingRuleWins_OverLaterRules()
    {
        var table = Compile(PolicyRoutingTableData.Document(
            rules: [PolicyRoutingTableData.Rule("vnd", "currency", "==", "\"VND\"", "rule-a"), PolicyRoutingTableData.Rule("any-vnd", "currency", "!=", "\"EUR\"", "rule-b")]));

        var route = table.Route(DomainTestData.CreateReservation(), Context);

        route.RuleName.Should().Be("vnd");
        route.Strategy.Strategy.StrategyName.Should().Be("rule-a");
        route.ExperimentId.Should().BeNull();
        route.Arm.Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_NoRuleMatches_UsesDefaultWithoutRuleName()
    {
        var table = Compile(PolicyRoutingTableData.Document(rules: [PolicyRoutingTableData.Rule("eur", "currency", "==", "\"EUR\"", "rule-a")]));

        var route = table.Route(DomainTestData.CreateReservation(), Context);

        route.Strategy.Strategy.StrategyName.Should().Be("policy-default");
        route.RuleName.Should().BeNull();
        route.ExperimentId.Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_ShippedCurrencyRule_EurGoesToCSharpStrategy_VndGoesToPolicy()
    {
        var table = Compile(PolicyRoutingTableData.Document(
            rules: [PolicyRoutingTableData.Rule("other-currency", "currency", "!=", "\"VND\"", "DefaultDecisionStrategy")]));

        var eur = table.Route(DomainTestData.CreateReservation(currency: "EUR"), Context);
        var vnd = table.Route(DomainTestData.CreateReservation(currency: "VND"), Context);

        eur.Strategy.Strategy.StrategyName.Should().Be("DefaultDecisionStrategy");
        eur.RuleName.Should().Be("other-currency");
        vnd.Strategy.Strategy.StrategyName.Should().Be("policy-default");
        vnd.RuleName.Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_MetadataKeyInWhen_MatchesDeclaredKey()
    {
        var keys = new Dictionary<string, FieldType> { ["segment"] = FieldType.Text };
        var table = Compile(
            PolicyRoutingTableData.Document(rules: [PolicyRoutingTableData.Rule("vip", "metadata.segment", "==", "\"vip\"", "rule-a")], metadataKeys: keys),
            keys);

        var vip = table.Route(DomainTestData.CreateReservation(metadata: new Dictionary<string, string> { ["segment"] = "vip" }), Context);
        var other = table.Route(DomainTestData.CreateReservation(metadata: new Dictionary<string, string> { ["segment"] = "std" }), Context);
        var missing = table.Route(DomainTestData.CreateReservation(), Context);

        vip.RuleName.Should().Be("vip");
        other.RuleName.Should().BeNull();
        missing.RuleName.Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_InsideArm_ReturnsArmStrategyWithExperimentAndArm()
    {
        var table = Compile(PolicyRoutingTableData.Document(experiment: PolicyRoutingTableData.Experiment("customer", arms: [PolicyRoutingTableData.Arm("all", "arm-a", 0, 10_000, 10_000)])));

        var route = table.Route(DomainTestData.CreateReservation(), Context);

        route.Strategy.Strategy.StrategyName.Should().Be("arm-a");
        route.ExperimentId.Should().Be("exp-1");
        route.Arm.Should().Be("all");
        route.RuleName.Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_OutsideEveryArm_FallsThroughToRulesThenDefault()
    {
        var table = Compile(PolicyRoutingTableData.Document(
            rules: [PolicyRoutingTableData.Rule("eur", "currency", "==", "\"EUR\"", "rule-a")],
            experiment: PolicyRoutingTableData.Experiment("customer", arms: [PolicyRoutingTableData.Arm("none", "arm-a", 0, 10_000, 0)])));

        var vnd = table.Route(DomainTestData.CreateReservation(), Context);
        var eur = table.Route(DomainTestData.CreateReservation(currency: "EUR"), Context);

        vnd.Strategy.Strategy.StrategyName.Should().Be("policy-default");
        vnd.ExperimentId.Should().BeNull();
        vnd.Arm.Should().BeNull();
        eur.RuleName.Should().Be("eur");
        eur.ExperimentId.Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_ExperimentWhenNotMatched_SkipsExperiment()
    {
        var table = Compile(PolicyRoutingTableData.Document(experiment: PolicyRoutingTableData.Experiment(
            "customer", "currency", "==", "\"EUR\"", [PolicyRoutingTableData.Arm("all", "arm-a", 0, 10_000, 10_000)])));

        var vnd = table.Route(DomainTestData.CreateReservation(), Context);
        var eur = table.Route(DomainTestData.CreateReservation(currency: "EUR"), Context);

        vnd.ExperimentId.Should().BeNull();
        vnd.Strategy.Strategy.StrategyName.Should().Be("policy-default");
        eur.ExperimentId.Should().Be("exp-1");
        eur.Strategy.Strategy.StrategyName.Should().Be("arm-a");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_ArmBoundary_StartIncludedAndActiveEndExcluded()
    {
        var reservations = Enumerable.Range(0, 3_000).Select(_ => DomainTestData.CreateReservation(customer: DomainTestData.CreateMember())).ToArray();
        var buckets = reservations.Select(r => Bucket(r.Customer.CustomerId.GetValueOrDefault())).ToArray();
        var start = buckets[0];
        var edge = buckets.Select(b => b).Where(b => b > start).Min();

        // Nhánh [start, edge) gồm ô start nhưng loại ô edge (ô nhỏ nhất lớn hơn start trong mẫu).
        var table = Compile(PolicyRoutingTableData.Document(experiment: PolicyRoutingTableData.Experiment(
            "customer", arms: [PolicyRoutingTableData.Arm("edge", "arm-a", start, 10_000, edge - start)])));

        table.Route(reservations[0], Context).Arm.Should().Be("edge");
        table.Route(reservations[Array.IndexOf(buckets, edge)], Context).Arm.Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_CasualCustomer_SplitsByReservationId()
    {
        var table = Compile(PolicyRoutingTableData.Document(experiment: PolicyRoutingTableData.Experiment(
            "customer", arms: [PolicyRoutingTableData.Arm("low", "arm-a", 0, 5_000, 5_000), PolicyRoutingTableData.Arm("high", "arm-b", 5_000, 10_000, 5_000)])));

        var arms = Enumerable.Range(0, 400)
            .Select(_ => table.Route(DomainTestData.CreateReservation(customer: DomainTestData.CreateGuest()), Context).Arm)
            .ToArray();

        arms.Distinct().Should().BeEquivalentTo(["low", "high"], "khách vãng lai không mã khách nên mỗi đơn rơi một ô riêng");
        var sameOrder = DomainTestData.CreateReservation(customer: DomainTestData.CreateGuest());
        table.Route(sameOrder, Context).Arm.Should().Be(table.Route(sameOrder, Context).Arm);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_UnitCustomer_SameCustomerTwoReservationsSameArm()
    {
        var table = Compile(PolicyRoutingTableData.Document(experiment: PolicyRoutingTableData.Experiment(
            "customer", arms: [PolicyRoutingTableData.Arm("low", "arm-a", 0, 5_000, 5_000), PolicyRoutingTableData.Arm("high", "arm-b", 5_000, 10_000, 5_000)])));

        foreach (var _ in Enumerable.Range(0, 50))
        {
            var customer = DomainTestData.CreateMember();
            var first = table.Route(DomainTestData.CreateReservation(customer: customer), Context);
            var second = table.Route(DomainTestData.CreateReservation(customer: customer), Context);
            second.Arm.Should().Be(first.Arm);
        }
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_UnitReservation_SameCustomerSplitsAcrossReservations()
    {
        var table = Compile(PolicyRoutingTableData.Document(experiment: PolicyRoutingTableData.Experiment(
            "reservation", arms: [PolicyRoutingTableData.Arm("low", "arm-a", 0, 5_000, 5_000), PolicyRoutingTableData.Arm("high", "arm-b", 5_000, 10_000, 5_000)])));
        var customer = DomainTestData.CreateMember();

        var arms = Enumerable.Range(0, 200)
            .Select(_ => table.Route(DomainTestData.CreateReservation(customer: customer), Context).Arm)
            .Distinct();

        arms.Should().BeEquivalentTo(["low", "high"]);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Compile_UnknownStrategyNames_ThrowsInvalidOperationListingEachName()
    {
        var document = PolicyRoutingTableData.Document(
            rules: [PolicyRoutingTableData.Rule("r", "currency", "==", "\"EUR\"", "no-such-rule")],
            experiment: PolicyRoutingTableData.Experiment("customer", arms: [PolicyRoutingTableData.Arm("a", "no-such-arm", 0, 10_000, 100)]));

        var act = () => Compile(document);

        act.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain("no-such-rule").And.Contain("no-such-arm");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Compile_ExperimentWithoutSecret_Throws()
    {
        var document = PolicyRoutingTableData.Document(experiment: PolicyRoutingTableData.Experiment("customer", arms: [PolicyRoutingTableData.Arm("a", "arm-a", 0, 10_000, 100)]));

        FluentActions.Invoking(() => CompileWithSecret(document, null)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => CompileWithSecret(document, [])).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Compile_NoExperimentAndNoSecret_Works()
    {
        var act = () => CompileWithSecret(PolicyRoutingTableData.Document(), null);

        act.Should().NotThrow();
    }

    private static int Bucket(Guid customerId) => ExperimentBucketer.Bucket(Secret, "exp-1", "salt-1", customerId.ToString("D"));

    private static PolicyRoutingTable Compile(RoutingDocument document, IReadOnlyDictionary<string, FieldType>? metadataKeys = null) =>
        CompileWithSecret(document, Secret, metadataKeys);

    private static PolicyRoutingTable CompileWithSecret(RoutingDocument document, byte[]? secret, IReadOnlyDictionary<string, FieldType>? metadataKeys = null) =>
        PolicyRoutingTable.Compile(document, PolicyRoutingTableData.Strategies, metadataKeys ?? new Dictionary<string, FieldType>(), secret);
}
