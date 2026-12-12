using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.DTOs.Decisions;
using Shared.DecisionContractSDK.DTOs.Mappings;
using Shared.DecisionContractSDK.Enums;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Sdk.Contracts;

/// <summary>
/// CT-05: <c>customer.history.events</c> của contract v3 — deserialize chặt (loại lạ, thiếu offset ⇒ lỗi JSON, thành 400 ở API) và ánh xạ
/// kiểm các quy tắc ngoài schema (quá 20, phần tử null, không mới nhất trước, không trước <c>requestedAt</c>, vượt bộ đếm cùng loại)
/// bằng <see cref="ContractValidationException"/> mã <c>INVALID_HISTORY_EVENTS</c>; request kiểu cũ (không có <c>events</c>) vẫn hợp lệ.
/// </summary>
public class HistoryEventsMappingTests
{
    private const string Code = "INVALID_HISTORY_EVENTS";

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void ToDomain_ValidEvents_MapsInOrder()
    {
        var reservation = ContractSamples.DeserializeRequest(HistoryEventSamples.RequestWith(HistoryEventSamples.Valid)).ToDomain();

        var events = ContractSamples.Required(reservation.Customer.History).Events;
        events.Select(item => item.Type).Should().Equal(
            CustomerHistoryEventType.COMPLETED, CustomerHistoryEventType.NO_SHOW, CustomerHistoryEventType.LATE_CANCELLED);
        events[2].OccurredAt.Should().Be(new DateTimeOffset(2026, 9, 1, 10, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData("absent")]
    [InlineData("null")]
    [InlineData("empty")]
    public void ToDomain_NoEvents_MapsEmptyList_Theory(string shape)
    {
        var json = shape switch
        {
            "absent" => ContractSamples.RequestJson,
            "null" => HistoryEventSamples.RequestWithNode(null),
            _ => HistoryEventSamples.RequestWithNode(new JsonArray())
        };

        var reservation = ContractSamples.DeserializeRequest(json).ToDomain();

        ContractSamples.Required(reservation.Customer.History).Events.Should().BeEmpty();
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void ToDomain_SameInstantDifferentOffsets_IsAccepted()
    {
        var json = HistoryEventSamples.RequestWith(
            ("COMPLETED", "2026-11-02T20:00:00+07:00"),
            ("NO_SHOW", "2026-11-02T13:00:00Z"),
            ("COMPLETED", "2026-11-02T13:00:00Z"));

        var act = () => ContractSamples.DeserializeRequest(json).ToDomain();

        act.Should().NotThrow();
    }

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData("wrong-order", "customer.history.events[1].occurredAt")]
    [InlineData("equal-requested-at", "customer.history.events[0].occurredAt")]
    [InlineData("after-requested-at", "customer.history.events[0].occurredAt")]
    [InlineData("over-no-show-counter", "customer.history.events")]
    [InlineData("payment-expired-counter-zero", "customer.history.events")]
    [InlineData("more-than-20", "customer.history.events")]
    [InlineData("null-element", "customer.history.events[1]")]
    public void ToDomain_InvalidEvents_ThrowsContractValidation_Theory(string scenario, string field)
    {
        var json = scenario switch
        {
            "wrong-order" => HistoryEventSamples.RequestWith(("NO_SHOW", "2026-10-20T18:00:00+07:00"), ("COMPLETED", "2026-11-02T20:00:00+07:00")),
            "equal-requested-at" => HistoryEventSamples.RequestWith(("COMPLETED", "2026-11-18T02:15:00Z")),
            "after-requested-at" => HistoryEventSamples.RequestWith(("COMPLETED", "2026-11-18T09:15:01+07:00")),
            "over-no-show-counter" => HistoryEventSamples.RequestWith(("NO_SHOW", "2026-10-20T18:00:00+07:00"), ("NO_SHOW", "2026-10-01T18:00:00+07:00")),
            "payment-expired-counter-zero" => HistoryEventSamples.RequestWith(("PAYMENT_EXPIRED", "2026-10-20T18:00:00+07:00")),
            "more-than-20" => HistoryEventSamples.RequestWith(Enumerable.Range(0, 21)
                .Select(i => ("COMPLETED", new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero).AddDays(-i).ToString("O")))
                .ToArray()),
            _ => HistoryEventSamples.RequestWithNode(new JsonArray(
                new JsonObject { ["type"] = "COMPLETED", ["occurredAt"] = "2026-11-02T20:00:00+07:00" }, null))
        };
        var dto = ContractSamples.DeserializeRequest(json);

        var act = () => dto.ToDomain();

        var error = act.Should().Throw<ContractValidationException>().Which;
        error.ErrorCode.Should().Be(Code);
        error.FieldName.Should().Be(field);
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void ToDomain_TwentyEventsWithinCounters_IsAccepted()
    {
        var dto = ContractSamples.DeserializeRequest(ContractSamples.MutateRequest(root =>
        {
            var history = HistoryEventSamples.History(root);
            history["completedCount"] = 20;
            history["events"] = HistoryEventSamples.ToArray(Enumerable.Range(0, 20)
                .Select(i => ("COMPLETED", new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero).AddDays(-i).ToString("O"))));
        }));

        ContractSamples.Required(dto.ToDomain().Customer.History).Events.Should().HaveCount(20);
    }

    [Fact]
    [Trait("CatalogId", "CT-05")]
    public void ToDomain_UndefinedTypeOnDto_ThrowsContractValidation()
    {
        var dto = ContractSamples.DeserializeRequest(ContractSamples.RequestJson);
        var history = ContractSamples.Required(dto.Customer.History);
        var tampered = new DecisionRequestDto
        {
            ReservationId = dto.ReservationId,
            BranchId = dto.BranchId,
            BranchTimeZone = dto.BranchTimeZone,
            Items = dto.Items,
            Customer = new CustomerDto
            {
                IsGuest = dto.Customer.IsGuest,
                CustomerId = dto.Customer.CustomerId,
                Tier = dto.Customer.Tier,
                MemberSince = dto.Customer.MemberSince,
                History = new CustomerHistoryDto
                {
                    CompletedCount = history.CompletedCount,
                    NoShowCount = history.NoShowCount,
                    CancelledCount = history.CancelledCount,
                    Events = [new CustomerHistoryEventDto { Type = (CustomerHistoryEventType)99, OccurredAt = dto.RequestedAt.AddDays(-1) }]
                }
            },
            TotalPrice = dto.TotalPrice,
            Currency = dto.Currency,
            Channel = dto.Channel,
            RequestedAt = dto.RequestedAt
        };

        var act = () => tampered.ToDomain();

        act.Should().Throw<ContractValidationException>().Which.FieldName.Should().Be("customer.history.events[0].type");
    }

    [Theory]
    [Trait("CatalogId", "CT-05")]
    [InlineData("unknown-type", "{\"type\":\"REFUNDED\",\"occurredAt\":\"2026-11-02T20:00:00+07:00\"}")]
    [InlineData("lower-case-type", "{\"type\":\"completed\",\"occurredAt\":\"2026-11-02T20:00:00+07:00\"}")]
    [InlineData("numeric-type", "{\"type\":0,\"occurredAt\":\"2026-11-02T20:00:00+07:00\"}")]
    [InlineData("no-offset", "{\"type\":\"COMPLETED\",\"occurredAt\":\"2026-11-02T20:00:00\"}")]
    [InlineData("missing-occurred-at", "{\"type\":\"COMPLETED\"}")]
    [InlineData("unknown-field", "{\"type\":\"COMPLETED\",\"occurredAt\":\"2026-11-02T20:00:00Z\",\"bookingId\":\"x\"}")]
    public void Deserialize_MalformedEvent_ThrowsJsonException_Theory(string scenario, string eventJson)
    {
        _ = scenario;
        var json = HistoryEventSamples.RequestWithNode(new JsonArray(JsonNode.Parse(eventJson)));

        var act = () => JsonSerializer.Deserialize<DecisionRequestDto>(json, TadssJson.Options);

        act.Should().Throw<JsonException>();
    }
}
