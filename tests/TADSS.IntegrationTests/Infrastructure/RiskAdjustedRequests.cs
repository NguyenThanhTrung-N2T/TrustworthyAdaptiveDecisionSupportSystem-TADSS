using System.Text.Json.Nodes;
using Shared.DecisionContractSDK.Domain;
using TADSS.UnitTests.TestData;
using static TADSS.UnitTests.TestData.RiskAdjustedVectors;

namespace TADSS.IntegrationTests.Infrastructure;

/// <summary>
/// Dựng body <c>POST /api/v3/decisions</c> cho IT-17 / FI-15 từ chân dung khách P0…P10 (<see cref="CustomerPersonas"/>, plan 6D-C Mục 6.1) và ca vector của
/// <c>RiskAdjusted</c> (<see cref="RiskAdjustedVectors"/>, sinh bằng <c>tools/evidence/risk_vectors.py</c>): khách lấy từ chân dung, đơn (phút đặt trước, tổng tiền,
/// tiền tệ) và mọi số kỳ vọng lấy từ file vector, không viết tay. Phần còn lại giữ request mẫu của INTEGRATION_SPEC (<see cref="ContractSamples"/>).
/// </summary>
internal static class RiskAdjustedRequests
{
    /// <summary>Tên strategy <c>RiskAdjusted</c>.</summary>
    public const string RiskAdjustedStrategy = "RiskAdjustedDecisionStrategy";

    /// <summary>Tên strategy <c>Default</c>.</summary>
    public const string DefaultStrategy = "DefaultDecisionStrategy";

    /// <summary>Thời lượng mỗi đơn (như request mẫu).</summary>
    private static readonly TimeSpan ItemDuration = TimeSpan.FromHours(2);

    /// <summary>Chân dung P0…P10 theo thứ tự của <see cref="CustomerPersonas.All"/>, kèm ca vector tương ứng.</summary>
    public static IReadOnlyList<Persona> Personas { get; } =
        CustomerPersonas.All.Select(item => new Persona(item.Code, item.Customer, Get(VectorIdOf(item.Code)), item.RoutedToRiskAdjusted)).ToList();

    /// <summary>Chân dung theo mã (<c>P0</c>…<c>P10</c>).</summary>
    public static Persona Of(string code) => Personas.Single(persona => persona.Code == code);

    /// <summary>
    /// Ca vector của một chân dung: P3 lấy ca giờ cao điểm (<c>P3-peak</c>, nền là Default theo <c>appsettings.json</c>), P7 lấy <c>c</c> = 2 như
    /// <see cref="CustomerPersonas.All"/>; các chân dung khác trùng mã.
    /// </summary>
    public static string VectorIdOf(string code) => code switch
    {
        "P3" => "P3-peak",
        "P7" => "P7-c2",
        _ => code,
    };

    /// <summary>Khách của một ca vector không thuộc chân dung (ví dụ ca bảng <c>hotel-v1</c>): hạng, vãng lai và lịch sử của chính ca đó.</summary>
    public static CustomerProfile CustomerOf(RiskVector vector) =>
        vector.Guest ? DomainTestData.CreateGuest(vector.History) : DomainTestData.CreateMember(vector.Tier, vector.History);

    /// <summary>
    /// Body request của khách <paramref name="customer"/> cho đơn của <paramref name="vector"/>. <paramref name="requestedAt"/> khác mốc của vector thì cả giờ chơi lẫn
    /// sự kiện có ngày dịch theo cùng khoảng (tuổi sự kiện và phút đặt trước giữ nguyên, nên kỳ vọng của vector vẫn đúng).
    /// </summary>
    public static string Build(CustomerProfile customer, RiskVector vector, Guid customerId, Guid reservationId, DateTimeOffset? requestedAt = null)
    {
        var requested = requestedAt ?? vector.RequestedAt;
        var shift = requested - vector.RequestedAt;
        var start = requested.AddMinutes(vector.LeadMinutes);
        return ContractSamples.MutateRequest(root =>
        {
            root["reservationId"] = reservationId.ToString();
            root["requestedAt"] = DecisionRequests.Format(requested);
            root["totalPrice"] = vector.TotalPrice;
            root["currency"] = vector.Currency;
            var item = ContractSamples.Object(root["items"]?[0]);
            item["startTime"] = DecisionRequests.Format(start);
            item["endTime"] = DecisionRequests.Format(start + ItemDuration);
            item["price"] = vector.TotalPrice;
            root["customer"] = Customer(customer, customerId, shift);
        });
    }

    /// <summary>Cùng <paramref name="body"/> nhưng đổi <c>requestedAt</c> (giờ chơi, khách giữ nguyên; <c>requestedAt</c> không thuộc hash của request).</summary>
    public static string WithRequestedAt(string body, DateTimeOffset requestedAt)
    {
        var root = ContractSamples.Object(JsonNode.Parse(body));
        root["requestedAt"] = DecisionRequests.Format(requestedAt);
        return root.ToJsonString();
    }

    private static JsonObject Customer(CustomerProfile customer, Guid customerId, TimeSpan shift)
    {
        var node = new JsonObject
        {
            ["customerId"] = customer.IsGuest ? null : customerId.ToString(),
            ["isGuest"] = customer.IsGuest,
            ["tier"] = customer.Tier.ToString(),
            ["memberSince"] = customer.MemberSince is { } since ? DecisionRequests.Format(since) : null,
        };
        if (customer.History is not { } history)
        {
            node["history"] = null;
            return node;
        }

        var historyNode = new JsonObject
        {
            ["completedCount"] = history.CompletedCount,
            ["noShowCount"] = history.NoShowCount,
            ["cancelledCount"] = history.CancelledCount,
            ["lateCancelledCount"] = history.LateCancelledCount,
            ["paymentExpiredCount"] = history.PaymentExpiredCount,
            ["lastCompletedAt"] = history.LastCompletedAt is { } last ? DecisionRequests.Format(last + shift) : null,
        };
        // Không có sự kiện có ngày ⇒ không gửi events (dạng request trước T26), như vector
        if (history.Events.Count > 0)
        {
            historyNode["events"] = HistoryEventSamples.ToArray(
                history.Events.Select(item => (item.Type.ToString(), DecisionRequests.Format(item.OccurredAt + shift))));
        }

        node["history"] = historyNode;
        return node;
    }

    /// <summary>Một chân dung: mã, khách, ca vector của nó và kỳ vọng định tuyến <c>HasAdverseHistory</c> với bộ đếm mặc định.</summary>
    internal sealed record Persona(string Code, CustomerProfile Customer, RiskVector Vector, bool Routed)
    {
        /// <summary>Body request của chân dung với khách và đơn riêng (xem <see cref="Build"/>).</summary>
        public string Body(Guid customerId, Guid reservationId, DateTimeOffset? requestedAt = null) =>
            Build(Customer, Vector, customerId, reservationId, requestedAt);
    }
}
