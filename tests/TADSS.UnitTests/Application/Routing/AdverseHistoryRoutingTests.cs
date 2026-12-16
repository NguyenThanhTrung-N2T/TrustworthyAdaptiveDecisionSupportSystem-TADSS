using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Options;
using TADSS.Application.Routing;
using TADSS.Infrastructure.Configuration;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Application.Routing;

/// <summary>
/// UT-20 (phần định tuyến, P6-81): điều kiện <c>HasAdverseHistory</c> khớp khi tổng các bộ đếm của <c>AdverseHistoryCounters</c> (mặc định <c>NoShow</c> +
/// <c>LateCancelled</c>) trong lịch sử khách lớn hơn 0; khách vãng lai hoặc không có lịch sử là <c>false</c>; kết hợp AND với điều kiện khác; bộ đếm tùy chọn;
/// <c>Signature</c> đổi khi đổi điều kiện hoặc bộ đếm; chân dung P0…P10 của plan 6D-C Mục 6.1 định tuyến đúng kỳ vọng; cấu hình đè bằng biến môi trường
/// đúng dạng compose deploy bind đúng.
/// </summary>
public class AdverseHistoryRoutingTests
{
    private const string Default = StrategyRouterTests.Default;
    private const string Mock = StrategyRouterTests.Mock;

    private static StrategyRoutingOptions Options(bool adverse, params string[] counters) => new()
    {
        DefaultStrategy = Default,
        AdverseHistoryCounters = [.. counters],
        Rules = [StrategyRouterTests.Rule("risk", Mock, when => when.HasAdverseHistory = adverse)]
    };

    private static Reservation WithCustomer(CustomerProfile customer, DateTimeOffset? start = null) =>
        DomainTestData.CreateReservation(items: [DomainTestData.CreateItem(start ?? DomainTestData.FridayPeakStart)], customer: customer);

    private static CustomerProfile Member(int noShow = 0, int lateCancelled = 0, int cancelled = 0, int paymentExpired = 0, int completed = 5, CustomerTier tier = CustomerTier.STANDARD) =>
        DomainTestData.CreateMember(tier, new CustomerHistory(completed, noShow, cancelled, lateCancelled, paymentExpired, null));

    private static bool IsRouted(StrategyRoutingOptions options, Reservation reservation)
    {
        using var router = StrategyRouterTests.CreateRouter(options);
        return router.Route(reservation).RuleName == "risk";
    }

    /// <summary>Bộ đếm mặc định (không truyền): chỉ <c>NoShow</c> và <c>LateCancelled</c> làm khớp; <c>Cancelled</c> và <c>PaymentExpired</c> thì không.</summary>
    [Theory]
    [Trait("CatalogId", "UT-20")]
    [InlineData(1, 0, 0, 0, true)]
    [InlineData(0, 1, 0, 0, true)]
    [InlineData(2, 3, 0, 0, true)]
    [InlineData(0, 0, 3, 0, false)]
    [InlineData(0, 0, 0, 4, false)]
    [InlineData(0, 0, 3, 4, false)]
    [InlineData(0, 0, 0, 0, false)]
    public void Route_DefaultCounters_MatchesOnlyNoShowAndLateCancelled_Theory(int noShow, int lateCancelled, int cancelled, int paymentExpired, bool expectedMatch)
    {
        var customer = Member(noShow, lateCancelled, cancelled, paymentExpired);

        IsRouted(Options(adverse: true), WithCustomer(customer)).Should().Be(expectedMatch);
        IsRouted(Options(adverse: false), WithCustomer(customer)).Should().Be(!expectedMatch, "HasAdverseHistory: false là phủ định của true");
    }

    /// <summary>Bộ đếm tùy chọn: mỗi bộ đếm được chọn một mình thì chỉ nó làm khớp (PT dùng <c>Cancelled</c> cho dữ liệu khách sạn).</summary>
    [Theory]
    [Trait("CatalogId", "UT-20")]
    [InlineData("NoShow", 1, 0, 0, 0, true)]
    [InlineData("NoShow", 0, 1, 3, 4, false)]
    [InlineData("LateCancelled", 0, 1, 0, 0, true)]
    [InlineData("LateCancelled", 1, 0, 3, 4, false)]
    [InlineData("Cancelled", 0, 0, 3, 0, true)]
    [InlineData("Cancelled", 1, 1, 0, 4, false)]
    [InlineData("PaymentExpired", 0, 0, 0, 4, true)]
    [InlineData("PaymentExpired", 1, 1, 3, 0, false)]
    [InlineData("cancelled", 0, 0, 3, 0, true)]
    public void Route_CustomSingleCounter_MatchesOnlyThatCounter_Theory(string counter, int noShow, int lateCancelled, int cancelled, int paymentExpired, bool expectedMatch)
    {
        var customer = Member(noShow, lateCancelled, cancelled, paymentExpired);

        IsRouted(Options(adverse: true, counter), WithCustomer(customer)).Should().Be(expectedMatch);
    }

    /// <summary>Nhiều bộ đếm được cộng lại: chỉ cần tổng lớn hơn 0.</summary>
    [Fact]
    [Trait("CatalogId", "UT-20")]
    public void Route_MultipleCounters_SumsThem()
    {
        var options = Options(adverse: true, "Cancelled", "PaymentExpired");

        IsRouted(options, WithCustomer(Member(cancelled: 1))).Should().BeTrue();
        IsRouted(options, WithCustomer(Member(paymentExpired: 1))).Should().BeTrue();
        IsRouted(options, WithCustomer(Member(noShow: 5, lateCancelled: 5))).Should().BeFalse();
    }

    /// <summary>Tổng các bộ đếm không tràn: bộ đếm lớn nhất của contract cộng thêm thiệt hại khác vẫn là có thiệt hại (cộng bằng <c>int</c> thì thành số âm).</summary>
    [Theory]
    [Trait("CatalogId", "UT-20")]
    [InlineData(1, int.MaxValue)]
    [InlineData(int.MaxValue, int.MaxValue)]
    public void Route_CountersSumBeyondIntRange_StillAdverse_Theory(int noShow, int lateCancelled)
    {
        var customer = Member(noShow, lateCancelled);

        IsRouted(Options(adverse: true), WithCustomer(customer)).Should().BeTrue();
        IsRouted(Options(adverse: false), WithCustomer(customer)).Should().BeFalse();
    }

    /// <summary>Khách vãng lai (kể cả khi request có lịch sử) và khách không có lịch sử luôn là "không có thiệt hại".</summary>
    [Fact]
    [Trait("CatalogId", "UT-20")]
    public void Route_GuestOrNoHistory_IsNotAdverse()
    {
        var history = new CustomerHistory(0, 3, 0, 3, 0, null);
        var guestWithHistory = WithCustomer(DomainTestData.CreateGuest(history));
        var guestNoHistory = WithCustomer(DomainTestData.CreateGuest());
        var memberNoHistory = WithCustomer(DomainTestData.CreateMember(CustomerTier.GOLD, history: null));

        foreach (var reservation in new[] { guestWithHistory, guestNoHistory, memberNoHistory })
        {
            IsRouted(Options(adverse: true), reservation).Should().BeFalse();
            IsRouted(Options(adverse: false), reservation).Should().BeTrue("điều kiện false khớp khách không có thiệt hại");
        }
    }

    /// <summary>AND với điều kiện khác: có thiệt hại nhưng sai hạng hoặc sai giờ thì không khớp; đủ cả hai thì khớp; rule sau nhận phần còn lại.</summary>
    [Fact]
    [Trait("CatalogId", "UT-20")]
    public void Route_CombinedWithOtherConditions_IsAnd()
    {
        var options = new StrategyRoutingOptions
        {
            DefaultStrategy = Default,
            Rules =
            [
                StrategyRouterTests.Rule("risk", Mock, when => { when.HasAdverseHistory = true; when.Tiers = [CustomerTier.STANDARD]; when.PeakHour = true; }),
                StrategyRouterTests.Rule("fallback", Default, when => when.IsGuest = false)
            ]
        };
        using var router = StrategyRouterTests.CreateRouter(options);

        router.Route(WithCustomer(Member(noShow: 1))).RuleName.Should().Be("risk");
        router.Route(WithCustomer(Member(noShow: 1, tier: CustomerTier.GOLD))).RuleName.Should().Be("fallback", "sai hạng");
        router.Route(WithCustomer(Member(noShow: 1), StrategyRouterTests.FridayOffPeak)).RuleName.Should().Be("fallback", "ngoài giờ cao điểm");
        router.Route(WithCustomer(Member())).RuleName.Should().Be("fallback", "không có thiệt hại");
    }

    /// <summary>Chân dung §6.1: P0, P4, P6 không vào <c>RiskAdjusted</c>; P1, P2, P3, P5, P7…P10 vào (bộ đếm mặc định).</summary>
    [Fact]
    [Trait("CatalogId", "UT-20")]
    public void Route_Personas_RoutedAsExpected()
    {
        CustomerPersonas.All.Select(persona => persona.Code).Should().Equal("P0", "P1", "P2", "P3", "P4", "P5", "P6", "P7", "P8", "P9", "P10");

        foreach (var (code, customer, routed) in CustomerPersonas.All)
        {
            IsRouted(Options(adverse: true), WithCustomer(customer)).Should().Be(routed, code);
        }
    }

    /// <summary>P7 đã "sửa mình" bao nhiêu lần chơi đủ cũng vẫn vào <c>RiskAdjusted</c> (bộ đếm thiệt hại không giảm; việc giảm cọc là của strategy).</summary>
    [Theory]
    [Trait("CatalogId", "UT-20")]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(50)]
    public void Route_P7_StaysRoutedRegardlessOfCleanVisits(int cleanVisits) =>
        IsRouted(Options(adverse: true), WithCustomer(CustomerPersonas.P7(cleanVisits))).Should().BeTrue();

    /// <summary>P4 với bộ đếm <c>PaymentExpired</c> (cấu hình tùy chọn) thì vào; P6 với <c>Cancelled</c> thì vào (PT dùng).</summary>
    [Fact]
    [Trait("CatalogId", "UT-20")]
    public void Route_Personas_FollowCustomCounters()
    {
        IsRouted(Options(adverse: true, "PaymentExpired"), WithCustomer(CustomerPersonas.P4())).Should().BeTrue();
        IsRouted(Options(adverse: true, "Cancelled"), WithCustomer(CustomerPersonas.P6())).Should().BeTrue();
        IsRouted(Options(adverse: true, "Cancelled"), WithCustomer(CustomerPersonas.P1())).Should().BeFalse();
    }

    /// <summary><c>Signature</c> đổi khi đổi điều kiện (true / false / không đặt) hoặc bộ đếm; cùng bộ đếm viết khác hoa thường hoặc thứ tự thì giống nhau; bộ đếm rỗng là mặc định.</summary>
    [Fact]
    [Trait("CatalogId", "UT-20")]
    public void Signature_ChangesWithConditionAndCounters()
    {
        var registry = StrategyRouterTests.Registry();
        string Sign(StrategyRoutingOptions options) => RoutingTable.Compile(options, registry).Signature;

        var adverseTrue = Sign(Options(adverse: true));
        Sign(Options(adverse: false)).Should().NotBe(adverseTrue);
        Sign(StrategyRouterTests.Routing(Default, StrategyRouterTests.Rule("risk", Mock, when => when.IsGuest = false))).Should().NotBe(adverseTrue);
        Sign(Options(adverse: true, "NoShow")).Should().NotBe(adverseTrue);
        Sign(Options(adverse: true, "NoShow", "Cancelled")).Should().NotBe(Sign(Options(adverse: true, "NoShow")));
        Sign(Options(adverse: true, "NoShow", "LateCancelled")).Should().Be(adverseTrue, "rỗng nghĩa là mặc định NoShow + LateCancelled");
        Sign(Options(adverse: true, "latecancelled", "NOSHOW")).Should().Be(adverseTrue, "không phân biệt hoa thường và thứ tự");
    }

    /// <summary>
    /// Cấu hình đè bằng biến môi trường đúng dạng compose deploy (<c>Tadss__Routing__Rules__0__When__HasAdverseHistory</c>,
    /// <c>Tadss__Routing__AdverseHistoryCounters__0</c>…) bind đúng, không lỗi binder, và router định tuyến theo đúng cấu hình đó.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "UT-20")]
    public void Read_EnvironmentVariableOverrides_BindsAndRoutes()
    {
        const string prefix = "UT20_ADVERSE_";
        var variables = new Dictionary<string, string>
        {
            [$"{prefix}Tadss__Routing__DefaultStrategy"] = Default,
            [$"{prefix}Tadss__Routing__Rules__0__Name"] = "risk",
            [$"{prefix}Tadss__Routing__Rules__0__Strategy"] = Mock,
            [$"{prefix}Tadss__Routing__Rules__0__When__HasAdverseHistory"] = "true",
            [$"{prefix}Tadss__Routing__AdverseHistoryCounters__0"] = "NoShow",
            [$"{prefix}Tadss__Routing__AdverseHistoryCounters__1"] = "Cancelled",
        };
        try
        {
            foreach (var (name, value) in variables)
            {
                Environment.SetEnvironmentVariable(name, value);
            }

            var configuration = new ConfigurationBuilder().AddEnvironmentVariables(prefix).Build();
            var failures = new List<string>();
            var source = new ConfigurationRoutingRulesSource(configuration);

            var options = source.Read(failures);

            failures.Should().BeEmpty();
            options.AdverseHistoryCounters.Should().Equal("NoShow", "Cancelled");
            options.Rules.Should().ContainSingle().Which.When.HasAdverseHistory.Should().BeTrue();
            using var router = StrategyRouterTests.CreateRouter(source);
            router.Route(WithCustomer(Member(cancelled: 2))).RuleName.Should().Be("risk");
            router.Route(WithCustomer(Member(lateCancelled: 2))).RuleName.Should().BeNull("LateCancelled không nằm trong bộ đếm đã đè");
        }
        finally
        {
            foreach (var name in variables.Keys)
            {
                Environment.SetEnvironmentVariable(name, null);
            }
        }
    }

    /// <summary>
    /// Lỗi cấu hình bộ đếm bị từ chối khi khởi động (fail-fast): giá trị đơn thay vì mảng, phần tử rỗng (do binder báo), tên lạ, trùng (kể cả khác hoa thường);
    /// thông báo nêu đường dẫn khóa và không in giá trị.
    /// </summary>
    [Theory]
    [Trait("CatalogId", "UT-20")]
    [InlineData("Tadss:Routing:AdverseHistoryCounters", "NoShow", "Tadss:Routing:AdverseHistoryCounters", "phải là danh sách")]
    [InlineData("Tadss:Routing:AdverseHistoryCounters:0", " ", "Tadss:Routing:AdverseHistoryCounters:0", "không chuyển được")]
    [InlineData("Tadss:Routing:AdverseHistoryCounters:0", "Bogus", "Tadss:Routing:AdverseHistoryCounters:0", "không phải bộ đếm hợp lệ")]
    public void StrategyRouter_InvalidCountersInConfiguration_RejectsAtStartup(string key, string value, string expectedKey, string expectedText)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Tadss:Routing:Rules:0:Name"] = "risk",
                ["Tadss:Routing:Rules:0:Strategy"] = Mock,
                ["Tadss:Routing:Rules:0:When:HasAdverseHistory"] = "true",
                [key] = value,
            })
            .Build();

        var act = () => StrategyRouterTests.CreateRouter(new ConfigurationRoutingRulesSource(configuration));

        var exception = act.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which;
        exception.Message.Should().Contain(expectedKey).And.Contain(expectedText);
        if (!string.IsNullOrWhiteSpace(value))
        {
            exception.Message.Should().NotContain(value);
        }
    }
}
