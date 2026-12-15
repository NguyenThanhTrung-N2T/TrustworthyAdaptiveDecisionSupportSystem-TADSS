using FluentAssertions;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Abstractions.Persistence;
using TADSS.IntegrationTests.Infrastructure;
using Xunit;

namespace TADSS.IntegrationTests.RiskAdjusted;

/// <summary>
/// IT-17 hành trình (2), (3), (5), giai đoạn PRIMARY (plan 6D-C Mục 3.4): host thật với <c>appsettings.json</c> và bảng thật, luật
/// <c>HasAdverseHistory</c> → <c>RiskAdjustedDecisionStrategy</c> và shadow Default cấp bằng biến môi trường. Khách sạch đi Default, khách có thiệt hại đi
/// <c>RiskAdjusted</c> với đúng mức của file vector; chỉ nhóm này có bản <c>SHADOW</c> của Default; gửi lại y hệt không tính lại; <c>RiskAdjusted</c> không cache.
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class RiskAdjustedPrimaryPhaseTests : RiskAdjustedTestBase
{
    private const int ConcurrentRequests = 50;
    private const int ConcurrentClients = 5;

    public RiskAdjustedPrimaryPhaseTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    /// <summary>
    /// (2) P0…P10 ⇒ chân dung có thiệt hại (theo <c>CustomerPersonas</c>) đi <c>RiskAdjusted</c> và khớp file vector (mức, tiền cọc, mã lý do, <c>riskAssessment</c>,
    /// dòng lý do ghi bảng <c>smashcourt-v1</c>); khách sạch đi Default; bản <c>SHADOW</c> Default chỉ có cho nhóm được định tuyến và bằng quyết định nền.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "IT-17")]
    public async Task PostDecision_PrimaryPhase_RoutesAdverseCustomersToRiskAdjusted()
    {
        UsePrimaryPhase();
        var routed = new Dictionary<Guid, RiskAdjustedRequests.Persona>();

        foreach (var persona in RiskAdjustedRequests.Personas)
        {
            var (response, reservationId) = await PostPersonaAsync(persona);
            if (persona.Routed)
            {
                AssertRiskAdjusted(response.Result, persona.Vector);
                routed.Add(reservationId, persona);
            }
            else
            {
                AssertDefault(response.Result, persona.Vector);
            }
        }

        routed.Values.Select(persona => persona.Code).Should().BeEquivalentTo(["P1", "P2", "P3", "P5", "P7", "P8", "P9", "P10"]);
        // Hàng đợi shadow một reader theo thứ tự: chân dung cuối (P10) được định tuyến nên khi đủ số bản, mọi việc trước đó đã xử lý xong
        var shadows = await WaitForShadowAsync(routed.Count);
        shadows.Select(row => row.ReservationId).Should().BeEquivalentTo(routed.Keys, "chỉ nhóm được định tuyến có shadow Default");
        foreach (var shadow in shadows)
        {
            var vector = routed[shadow.ReservationId].Vector;
            AssertRow(shadow, Default, vector.BaseStatus, vector.BaseRate, vector.Id);
        }

        AssertNoRiskAdjustedCacheKey();
    }

    /// <summary>
    /// (3) Gửi lại y hệt (cùng khóa) ⇒ cùng byte, một bản <c>PRIMARY</c>, strategy không chạy lại. Cùng khách khác <c>requestedAt</c> (khóa mới; <c>requestedAt</c> không
    /// thuộc hash) ⇒ khách sạch nhận <c>CACHE_HIT</c> của Default, còn khách có thiệt hại được <c>RiskAdjusted</c> tính lại (<c>AUTOMATED</c>, không cache); Redis
    /// chỉ có khóa của Default.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "IT-17")]
    public async Task PostDecision_ReplayAndNewRequestedAt_ReplaysOrRecomputesWithoutRiskAdjustedCache()
    {
        UsePrimaryPhase();
        var adverse = RiskAdjustedRequests.Of("P1");
        var clean = RiskAdjustedRequests.Of("P0");
        var key = NewKey();
        var customerId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();
        var body = adverse.Body(customerId, reservationId);

        var first = await PostDecisionAsync(body, key);
        var replay = await PostDecisionAsync(body, key);
        var later = await PostDecisionAsync(RiskAdjustedRequests.WithRequestedAt(body, EarlierRequestedAt(adverse)), NewKey());

        AssertRiskAdjusted(first.Result, adverse.Vector);
        replay.Bytes.Should().Equal(first.Bytes);
        AssertRiskAdjusted(later.Result, adverse.Vector);
        later.Result.DecisionId.Should().NotBe(first.Result.DecisionId);

        var cleanBody = clean.Body(Guid.NewGuid(), Guid.NewGuid());
        var cleanFirst = await PostDecisionAsync(cleanBody, NewKey());
        var cleanLater = await PostDecisionAsync(RiskAdjustedRequests.WithRequestedAt(cleanBody, EarlierRequestedAt(clean)), NewKey());

        cleanFirst.Result.ExecutionType.Should().Be(ExecutionType.AUTOMATED);
        cleanLater.Result.ExecutionType.Should().Be(ExecutionType.CACHE_HIT, "Default cache, requestedAt không thuộc hash");
        AssertDefault(cleanLater.Result, clean.Vector);

        var primaries = (await ReadExecutionsAsync()).Where(row => row.Role == ExecutionRole.PRIMARY && row.ReservationId == reservationId).ToList();
        primaries.Should().HaveCount(2, "lần gửi lại y hệt không ghi thêm bản PRIMARY");
        primaries.Should().OnlyContain(row => row.StrategyName == RiskAdjusted && !row.CacheHit);
        ReadCacheKeys().Should().NotBeEmpty().And.OnlyContain(cacheKey => cacheKey.Contains(Default, StringComparison.Ordinal));
    }

    /// <summary>Gửi sớm hơn 6 giờ: giờ chơi giữ nguyên nên ô đặt trước vẫn là <c>Days0To7</c> và kỳ vọng của file vector không đổi.</summary>
    private static DateTimeOffset EarlierRequestedAt(RiskAdjustedRequests.Persona persona) => persona.Vector.RequestedAt.AddHours(-6);

    /// <summary>
    /// (5) 50 request đồng thời của 50 khách (lặp lại các chân dung P0…P10, năm client song song) ⇒ mỗi đơn đúng strategy và đúng mức của file vector, không lẫn
    /// giữa các khách; audit có đúng 50 bản <c>PRIMARY</c> mang đúng tên strategy.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "IT-17")]
    public async Task PostDecision_ConcurrentCustomers_EachGetsOwnStrategyAndRate()
    {
        UsePrimaryPhase();
        var personas = RiskAdjustedRequests.Personas;
        var clients = Enumerable.Range(0, ConcurrentClients).Select(_ => CreateApiClient()).ToList();
        try
        {
            var posts = Enumerable.Range(0, ConcurrentRequests).Select(async index =>
            {
                var persona = personas[index % personas.Count];
                var (response, reservationId) = await PostPersonaAsync(persona, client: clients[index % clients.Count]);
                return (Persona: persona, Response: response, ReservationId: reservationId);
            });

            var results = await Task.WhenAll(posts);

            foreach (var (persona, response, _) in results)
            {
                if (persona.Routed)
                {
                    AssertRiskAdjusted(response.Result, persona.Vector);
                }
                else
                {
                    AssertDefault(response.Result, persona.Vector);
                }
            }

            var rows = (await ReadExecutionsAsync()).Where(row => row.Role == ExecutionRole.PRIMARY).ToList();
            rows.Should().HaveCount(ConcurrentRequests);
            foreach (var (persona, _, reservationId) in results)
            {
                rows.Should().ContainSingle(row => row.ReservationId == reservationId)
                    .Which.StrategyName.Should().Be(persona.Routed ? RiskAdjusted : Default, persona.Code);
            }
        }
        finally
        {
            clients.ForEach(client => client.Dispose());
        }
    }
}
