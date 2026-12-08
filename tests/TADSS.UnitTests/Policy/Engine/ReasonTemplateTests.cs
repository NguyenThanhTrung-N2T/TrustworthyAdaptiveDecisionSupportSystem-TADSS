using FluentAssertions;
using Shared.DecisionContractSDK.Domain;
using TADSS.Policy.Engine;
using TADSS.Policy.Facts;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Policy.Engine;

/// <summary>UT-16: dựng lý do từ chỗ giữ <c>{trường}</c>.</summary>
public class ReasonTemplateTests
{
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Render_FormatsNumbersRatesFlagsTextAndNulls()
    {
        var withDemand = PolicyFacts.From(
            DomainTestData.CreateReservation(totalPrice: 2_345_678.5m, demand: new DemandSnapshot(0.875m, 3)),
            DomainTestData.CreateContext());
        var withoutDemand = PolicyFacts.From(DomainTestData.CreateReservation(), DomainTestData.CreateContext());
        const string template = "{totalPrice} {currency}; lấp đầy {demand.occupancyRate}; khách lạ {customer.isGuest}; hạng {customer.tier}";

        ReasonTemplate.Render(template, withDemand).Should().Be("2,345,678.5 VND; lấp đầy 87.5%; khách lạ không; hạng GOLD");
        ReasonTemplate.Render("{demand.occupancyRate}", withoutDemand).Should().Be("không có");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Render_UnknownPlaceholderOrPlainText_KeptAsIs()
    {
        var facts = PolicyFacts.From(DomainTestData.CreateReservation(), DomainTestData.CreateContext());

        ReasonTemplate.Render("Áp dụng {customer.age} {x}", facts).Should().Be("Áp dụng {customer.age} {x}");
        ReasonTemplate.Render("Không có chỗ giữ.", facts).Should().Be("Không có chỗ giữ.");
    }
}
