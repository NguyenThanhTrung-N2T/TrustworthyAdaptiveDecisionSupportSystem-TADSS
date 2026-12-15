using System.Net;
using System.Text;
using FluentAssertions;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Abstractions.Persistence;
using TADSS.IntegrationTests.Infrastructure;
using TADSS.Runtime.Api.Common;
using TADSS.Strategies.RiskAdjusted;
using Xunit;

namespace TADSS.IntegrationTests.RiskAdjusted;

/// <summary>
/// IT-17 hành trình (1), giai đoạn shadow (plan 6D-C Mục 3.4): host thật với <c>appsettings.json</c> và bảng <c>smashcourt-v1</c> thật, chỉ bật
/// <c>Tadss__Shadow__Strategy = RiskAdjustedDecisionStrategy</c>. Mọi chân dung P0…P10 qua <c>POST /api/v3/decisions</c> (contract duy nhất; <c>/api/v2</c> trả 404) ⇒
/// quyết định thật là Default bằng quyết định nền của file vector; bản <c>SHADOW</c> của <c>RiskAdjusted</c> có đúng mức cọc của file vector (Mục 6.1).
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class RiskAdjustedShadowPhaseTests : RiskAdjustedTestBase
{
    public RiskAdjustedShadowPhaseTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    /// <summary>
    /// P0…P10 ⇒ response và bản <c>PRIMARY</c> của Default (quyết định nền); mỗi đơn một bản <c>SHADOW</c> của <c>RiskAdjusted</c> với trạng thái, mức và tiền cọc,
    /// mã lý do của file vector; Redis không có khóa của <c>RiskAdjusted</c>.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "IT-17")]
    public async Task PostDecision_ShadowPhase_DefaultDecidesAndRiskAdjustedShadowMatchesVectors()
    {
        UseShadowPhase();
        var reservations = new Dictionary<Guid, RiskAdjustedRequests.Persona>();

        foreach (var persona in RiskAdjustedRequests.Personas)
        {
            var (response, reservationId) = await PostPersonaAsync(persona);
            AssertDefault(response.Result, persona.Vector);
            reservations.Add(reservationId, persona);
        }

        var shadows = await WaitForShadowAsync(reservations.Count);
        shadows.Should().HaveCount(reservations.Count, "mỗi request đúng một bản SHADOW");
        var rows = await ReadExecutionsAsync();
        foreach (var (reservationId, persona) in reservations)
        {
            var vector = persona.Vector;
            var primary = rows.Should().ContainSingle(row => row.ReservationId == reservationId && row.Role == ExecutionRole.PRIMARY).Subject;
            AssertRow(primary, Default, vector.BaseStatus, vector.BaseRate, persona.Code);

            var shadow = shadows.Should().ContainSingle(row => row.ReservationId == reservationId).Subject;
            AssertRow(shadow, RiskAdjusted, vector.Expected.Status, vector.Expected.Rate, persona.Code);
            shadow.DepositAmount.Should().Be(vector.Expected.DepositAmount, persona.Code);
            shadow.IdempotencyKey.Should().BeNull();
            (shadow.ReasonCode == RiskAdjustedDecisionStrategy.RiskAdjustedDepositReasonCode)
                .Should().Be(vector.Expected.Raised, "{0}: chỉ quyết định bị nâng mang mã lý do của RiskAdjusted", persona.Code);
        }

        AssertNoRiskAdjustedCacheKey();
    }

    /// <summary>Contract v2 đã thay hẳn bằng v3 (P6-89): <c>POST /api/v2/decisions</c> với cùng body trả 404, không chạy strategy, không ghi audit.</summary>
    [Fact]
    [Trait("CatalogId", "IT-17")]
    public async Task PostDecision_LegacyV2Route_Returns404()
    {
        UseShadowPhase();
        var body = RiskAdjustedRequests.Of("P1").Body(Guid.NewGuid(), Guid.NewGuid());
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v2/decisions")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation(HttpHeaderNames.IdempotencyKey, NewKey());

        using var response = await Api.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        Strategies.InvocationCount.Should().Be(0);
        (await ReadExecutionsAsync()).Should().BeEmpty();
    }
}
