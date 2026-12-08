using FluentAssertions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using TADSS.Policy.Facts;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Policy.Facts;

/// <summary>UT-16: các trường tính sẵn của một request theo danh mục trường cố định (giờ chi nhánh, lịch sử, demand, metadata).</summary>
public class PolicyFactsTests
{
    private static readonly IReadOnlyDictionary<string, FieldType> SegmentKeys = new Dictionary<string, FieldType>
    {
        ["market_segment"] = FieldType.Text,
        ["party_size"] = FieldType.Number
    };

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void From_TimeFields_UseBranchLocalTimeOfEarliestStart()
    {
        // 03:00Z thứ Sáu 20/11/2026 = 10:00 giờ Việt Nam, ngoài khung cao điểm 17:00–21:00.
        var start = new DateTimeOffset(2026, 11, 20, 3, 0, 0, TimeSpan.Zero);
        var reservation = DomainTestData.CreateReservation(items: [DomainTestData.CreateItem(start)]);

        var facts = PolicyFacts.From(reservation, DomainTestData.CreateContext());

        facts.Get(FieldCatalog.LocalHour).Should().Be(FieldValue.Of(10m));
        facts.Get(FieldCatalog.DayOfWeek).Should().Be(FieldValue.Of("FRIDAY"));
        facts.Get(FieldCatalog.IsPeak).Should().Be(FieldValue.Of(false));
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void From_OtherBranchTimeZone_ConvertsToThatZone()
    {
        // 18:00 +07 = 11:00Z; Lisbon tháng 11 là UTC+0.
        var reservation = DomainTestData.CreateReservation(timeZone: DomainTestData.Lisbon);

        var facts = PolicyFacts.From(reservation, DomainTestData.CreateContext());

        facts.Get(FieldCatalog.LocalHour).Should().Be(FieldValue.Of(11m));
        facts.Get(FieldCatalog.DayOfWeek).Should().Be(FieldValue.Of("FRIDAY"));
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void From_IsPeak_MatchesBranchCalendar()
    {
        var reservation = DomainTestData.CreateReservation();
        var context = DomainTestData.CreateContext();

        var facts = PolicyFacts.From(reservation, context);

        facts.Get(FieldCatalog.IsPeak).Should().Be(FieldValue.Of(context.Calendar.IsPeak(reservation)));
        facts.Get(FieldCatalog.IsPeak).Bool.Should().BeTrue();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void From_TwoItems_LeadTimeDurationAndCountSpanAllItems()
    {
        // Đặt lúc 18/11 09:15 +07; lượt sớm nhất 20/11 18:00, lượt muộn nhất kết thúc 21:30 ⇒ 56,75 giờ và 210 phút.
        var first = DomainTestData.CreateItem(DomainTestData.FridayPeakStart, hours: 2);
        var second = DomainTestData.CreateItem(DomainTestData.FridayPeakStart.AddHours(1), hours: 2.5);
        var reservation = DomainTestData.CreateReservation(items: [second, first]);

        var facts = PolicyFacts.From(reservation, DomainTestData.CreateContext());

        facts.Get(FieldCatalog.LeadTimeHours).Should().Be(FieldValue.Of(56.75m));
        facts.Get(FieldCatalog.DurationMinutes).Should().Be(FieldValue.Of(210m));
        facts.Get(FieldCatalog.ItemCount).Should().Be(FieldValue.Of(2m));
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void From_LeadTimeHours_RoundsToTwoDecimals()
    {
        // 18/11 09:15 +07 tới 20/11 18:00:20 +07 = 56,7556 giờ ⇒ 56,76.
        var start = DomainTestData.FridayPeakStart.AddSeconds(20);
        var reservation = DomainTestData.CreateReservation(items: [DomainTestData.CreateItem(start)]);

        var facts = PolicyFacts.From(reservation, DomainTestData.CreateContext());

        facts.Get(FieldCatalog.LeadTimeHours).Should().Be(FieldValue.Of(56.76m));
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void From_NullHistory_CountersAreZeroAndExistsIsFalse()
    {
        var reservation = DomainTestData.CreateReservation(customer: DomainTestData.CreateGuest(history: null));

        var facts = PolicyFacts.From(reservation, DomainTestData.CreateContext());

        foreach (var counter in new[]
                 {
                     FieldCatalog.HistoryCompletedCount, FieldCatalog.HistoryNoShowCount, FieldCatalog.HistoryCancelledCount,
                     FieldCatalog.HistoryLateCancelledCount, FieldCatalog.HistoryPaymentExpiredCount
                 })
        {
            facts.Get(counter).Should().Be(FieldValue.Of(0m), counter);
        }

        facts.Get(FieldCatalog.HistoryExists).Should().Be(FieldValue.Of(false));
        facts.Get(FieldCatalog.CustomerIsGuest).Should().Be(FieldValue.Of(true));
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void From_History_CopiesEveryCounter()
    {
        var history = new CustomerHistory(completedCount: 7, noShowCount: 1, cancelledCount: 2, lateCancelledCount: 3,
            paymentExpiredCount: 4, lastCompletedAt: null);
        var reservation = DomainTestData.CreateReservation(customer: DomainTestData.CreateMember(CustomerTier.SILVER, history));

        var facts = PolicyFacts.From(reservation, DomainTestData.CreateContext());

        facts.Get(FieldCatalog.HistoryCompletedCount).Number.Should().Be(7m);
        facts.Get(FieldCatalog.HistoryNoShowCount).Number.Should().Be(1m);
        facts.Get(FieldCatalog.HistoryCancelledCount).Number.Should().Be(2m);
        facts.Get(FieldCatalog.HistoryLateCancelledCount).Number.Should().Be(3m);
        facts.Get(FieldCatalog.HistoryPaymentExpiredCount).Number.Should().Be(4m);
        facts.Get(FieldCatalog.HistoryExists).Should().Be(FieldValue.Of(true));
        facts.Get(FieldCatalog.CustomerTier).Should().Be(FieldValue.Of("SILVER"));
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void From_ScalarFields_MatchReservation()
    {
        var reservation = DomainTestData.CreateReservation(totalPrice: 480_000m, currency: "USD", channel: Channel.WALK_IN);

        var facts = PolicyFacts.From(reservation, DomainTestData.CreateContext());

        facts.Get(FieldCatalog.TotalPrice).Should().Be(FieldValue.Of(480_000m));
        facts.Get(FieldCatalog.Currency).Should().Be(FieldValue.Of("USD"));
        facts.Get(FieldCatalog.Channel).Should().Be(FieldValue.Of("WALK_IN"));
        facts.Get(FieldCatalog.CustomerIsGuest).Should().Be(FieldValue.Of(false));
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void From_Demand_PresentGivesValues_AbsentGivesNull()
    {
        var withDemand = PolicyFacts.From(
            DomainTestData.CreateReservation(demand: new DemandSnapshot(0.85m, 3)), DomainTestData.CreateContext());
        var withoutDemand = PolicyFacts.From(DomainTestData.CreateReservation(), DomainTestData.CreateContext());

        withDemand.Get(FieldCatalog.DemandOccupancyRate).Should().Be(FieldValue.Of(0.85m));
        withDemand.Get(FieldCatalog.DemandWaitlistCount).Should().Be(FieldValue.Of(3m));
        withoutDemand.Get(FieldCatalog.DemandOccupancyRate).IsNull.Should().BeTrue();
        withoutDemand.Get(FieldCatalog.DemandWaitlistCount).IsNull.Should().BeTrue();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void From_DeclaredMetadata_TypedByDeclaration_MissingOrUnparsableIsNull()
    {
        var present = DomainTestData.CreateReservation(metadata: new Dictionary<string, string>
        {
            ["market_segment"] = "Corporate",
            ["party_size"] = "4.5"
        });
        var missing = DomainTestData.CreateReservation(metadata: new Dictionary<string, string> { ["party_size"] = "bốn" });

        var presentFacts = PolicyFacts.From(present, DomainTestData.CreateContext(), SegmentKeys);
        var missingFacts = PolicyFacts.From(missing, DomainTestData.CreateContext(), SegmentKeys);

        presentFacts.Get("metadata.market_segment").Should().Be(FieldValue.Of("Corporate"));
        presentFacts.Get("metadata.party_size").Should().Be(FieldValue.Of(4.5m));
        missingFacts.Get("metadata.market_segment").Should().Be(FieldValue.Null(FieldType.Text));
        missingFacts.Get("metadata.party_size").Should().Be(FieldValue.Null(FieldType.Number));
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("true", true)]
    [InlineData("False", false)]
    public void From_DeclaredBoolMetadata_ParsesTrueFalse(string raw, bool expected)
    {
        var keys = new Dictionary<string, FieldType> { ["vip"] = FieldType.Bool };
        var reservation = DomainTestData.CreateReservation(metadata: new Dictionary<string, string> { ["vip"] = raw });

        PolicyFacts.From(reservation, DomainTestData.CreateContext(), keys).Get("metadata.vip").Should().Be(FieldValue.Of(expected));
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("yes")]
    [InlineData("1")]
    public void From_DeclaredBoolMetadata_UnparsableIsNull(string raw)
    {
        var keys = new Dictionary<string, FieldType> { ["vip"] = FieldType.Bool };
        var reservation = DomainTestData.CreateReservation(metadata: new Dictionary<string, string> { ["vip"] = raw });

        PolicyFacts.From(reservation, DomainTestData.CreateContext(), keys).Get("metadata.vip").Should().Be(FieldValue.Null(FieldType.Bool));
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Get_UndeclaredMetadataOrUnknownField_Throws()
    {
        var reservation = DomainTestData.CreateReservation(metadata: new Dictionary<string, string> { ["market_segment"] = "Corporate" });
        var facts = PolicyFacts.From(reservation, DomainTestData.CreateContext());

        facts.Invoking(f => f.Get("metadata.market_segment")).Should().Throw<ArgumentException>();
        facts.Invoking(f => f.Get("customer.age")).Should().Throw<ArgumentException>();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void FieldCatalog_TryGet_KnowsFixedFieldsAndDeclaredMetadataOnly()
    {
        FieldCatalog.TryGet(FieldCatalog.TotalPrice, SegmentKeys, out var priceType).Should().BeTrue();
        priceType.Should().Be(FieldType.Number);
        FieldCatalog.TryGet("metadata.market_segment", SegmentKeys, out var segmentType).Should().BeTrue();
        segmentType.Should().Be(FieldType.Text);
        FieldCatalog.TryGet("metadata.unknown", SegmentKeys, out _).Should().BeFalse();
        FieldCatalog.TryGet("customer.age", SegmentKeys, out _).Should().BeFalse();
        FieldCatalog.EnumValues[FieldCatalog.DayOfWeek].Should().Contain(["MONDAY", "SUNDAY"]).And.HaveCount(7);
        FieldCatalog.EnumValues[FieldCatalog.CustomerTier].Should().BeEquivalentTo(Enum.GetNames<CustomerTier>());
    }
}
