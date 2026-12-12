using FluentAssertions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using Xunit;

namespace TADSS.UnitTests.Sdk.Domain;

/// <summary>
/// CT-05 (lớp phòng thủ domain): <see cref="CustomerHistory"/> và <see cref="Reservation"/> giữ bất biến của sự kiện có ngày ngay cả khi
/// strategy hay test dựng domain không qua ánh xạ — tối đa 20, mới nhất trước, mỗi loại không vượt bộ đếm, loại phải định nghĩa,
/// mọi sự kiện trước <c>RequestedAt</c>; vi phạm ném <see cref="DomainInvariantException"/> mã <c>INVALID_HISTORY_EVENTS</c>.
/// </summary>
public class CustomerHistoryEventsTests
{
    private static readonly DateTimeOffset Base = new(2026, 11, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void Constructor_WithoutEvents_HasEmptyEvents()
    {
        new CustomerHistory(1, 0, 0, 0, 0, null).Events.Should().BeEmpty();
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void Constructor_ValidEvents_KeepsOrderAndCountOfMatchesCounters()
    {
        var history = new CustomerHistory(2, 1, 3, 4, 5, null,
        [
            new CustomerHistoryEvent(CustomerHistoryEventType.COMPLETED, Base),
            new CustomerHistoryEvent(CustomerHistoryEventType.NO_SHOW, Base),
            new CustomerHistoryEvent(CustomerHistoryEventType.COMPLETED, Base.AddDays(-1))
        ]);

        history.Events.Select(item => item.OccurredAt).Should().Equal(Base, Base, Base.AddDays(-1));
        history.CountOf(CustomerHistoryEventType.COMPLETED).Should().Be(2);
        history.CountOf(CustomerHistoryEventType.NO_SHOW).Should().Be(1);
        history.CountOf(CustomerHistoryEventType.CANCELLED).Should().Be(3);
        history.CountOf(CustomerHistoryEventType.LATE_CANCELLED).Should().Be(4);
        history.CountOf(CustomerHistoryEventType.PAYMENT_EXPIRED).Should().Be(5);
    }

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData("oldest-first")]
    [InlineData("over-counter")]
    [InlineData("more-than-20")]
    public void Constructor_InvalidEvents_ThrowsInvariant_Theory(string scenario)
    {
        IReadOnlyList<CustomerHistoryEvent> events = scenario switch
        {
            "oldest-first" =>
            [
                new CustomerHistoryEvent(CustomerHistoryEventType.COMPLETED, Base.AddDays(-1)),
                new CustomerHistoryEvent(CustomerHistoryEventType.COMPLETED, Base)
            ],
            "over-counter" => [new CustomerHistoryEvent(CustomerHistoryEventType.PAYMENT_EXPIRED, Base)],
            _ => Enumerable.Range(0, CustomerHistory.MaxEvents + 1)
                .Select(i => new CustomerHistoryEvent(CustomerHistoryEventType.COMPLETED, Base.AddDays(-i)))
                .ToArray()
        };

        var act = () => new CustomerHistory(30, 0, 0, 0, 0, null, events);

        act.Should().Throw<DomainInvariantException>().Which.InvariantCode.Should().Be("INVALID_HISTORY_EVENTS");
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void EventConstructor_UndefinedType_ThrowsInvariant()
    {
        var act = () => new CustomerHistoryEvent((CustomerHistoryEventType)99, Base);

        act.Should().Throw<DomainInvariantException>().Which.InvariantCode.Should().Be("INVALID_HISTORY_EVENTS");
    }

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData(0)]
    [InlineData(1)]
    public void Reservation_EventNotBeforeRequestedAt_ThrowsInvariant(int secondsAfterRequestedAt)
    {
        var requestedAt = Base.AddDays(1);
        var history = new CustomerHistory(1, 0, 0, 0, 0, null,
            [new CustomerHistoryEvent(CustomerHistoryEventType.COMPLETED, requestedAt.AddSeconds(secondsAfterRequestedAt))]);

        var act = () => CreateReservation(history, requestedAt);

        act.Should().Throw<DomainInvariantException>().Which.InvariantCode.Should().Be("INVALID_HISTORY_EVENTS");
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void Reservation_EventsBeforeRequestedAt_AreAccepted()
    {
        var requestedAt = Base.AddDays(1);
        var history = new CustomerHistory(1, 0, 0, 0, 0, null,
            [new CustomerHistoryEvent(CustomerHistoryEventType.COMPLETED, requestedAt.AddTicks(-1))]);

        var reservation = CreateReservation(history, requestedAt);

        reservation.Customer.History.Should().BeSameAs(history);
    }

    private static Reservation CreateReservation(CustomerHistory history, DateTimeOffset requestedAt)
    {
        var start = requestedAt.AddDays(2);
        return new Reservation(
            Guid.NewGuid(),
            Guid.NewGuid(),
            TimeZoneInfo.Utc,
            [new ReservationItem(Guid.NewGuid(), Guid.NewGuid(), start, start.AddHours(1), 100_000m)],
            new CustomerProfile(false, Guid.NewGuid(), CustomerTier.STANDARD, null, history),
            100_000m,
            "VND",
            Channel.ONLINE,
            requestedAt,
            null,
            null);
    }
}
