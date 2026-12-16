using System.Globalization;
using FluentAssertions;
using Shared.DecisionContractSDK.Enums;
using TADSS.UnitTests.TestData;
using Xunit;
using static TADSS.UnitTests.TestData.RiskAdjustedVectors;

namespace TADSS.UnitTests.Strategies;

/// <summary>
/// UT-18, đối chiếu Python ↔ C# (Epic 6D-C, T10): <see cref="TADSS.Strategies.RiskAdjusted.RiskAdjustedDecisionStrategy"/> phải trùng 100 % với
/// <c>tools/evidence/risk_table.score</c> trên 500 mẫu ngẫu nhiên có seed cộng 200 mẫu có sự kiện có ngày (T26) (<c>RiskAdjustedSampledVectors.json</c>, hai bảng thật, mọi kiểu biên) và
/// trên mọi đơn replay được của SmashCourt đã ẩn danh (<c>RiskAdjustedReplayVectors.json</c>, nền giả APPROVED theo hạng); không dung sai. Mỗi ca
/// kiểm như <see cref="RiskAdjustedDecisionStrategyVectorTests.AssertMatchesExpectationAsync"/>.
/// </summary>
public class RiskAdjustedDecisionStrategyCrossCheckTests
{
    public static TheoryData<string> SampledCases => CaseIdsOf(SampledFile);

    public static TheoryData<string> ReplayCases => CaseIdsOf(ReplayFile);

    public static TheoryData<string> VectorFiles => new() { NamedFile, SampledFile, ReplayFile };

    [Theory]
    [Trait("CatalogId", "UT-18")]
    [MemberData(nameof(SampledCases))]
    public Task EvaluateAsync_SampledVector_MatchesPythonExpectation(string id) =>
        RiskAdjustedDecisionStrategyVectorTests.AssertMatchesExpectationAsync(SampledFile, id);

    [Theory]
    [Trait("CatalogId", "UT-18")]
    [MemberData(nameof(ReplayCases))]
    public Task EvaluateAsync_ReplayVector_MatchesPythonExpectation(string id) =>
        RiskAdjustedDecisionStrategyVectorTests.AssertMatchesExpectationAsync(ReplayFile, id);

    /// <summary>Mọi file vector dựng trên đúng cấu hình runtime (ngưỡng của Default, mốc <c>requestedAt</c>), id không trùng.</summary>
    [Theory]
    [Trait("CatalogId", "UT-18")]
    [MemberData(nameof(VectorFiles))]
    public void VectorFile_Inputs_MatchRuntimeConfigurationAndTestData(string file)
    {
        var document = Of(file);

        document.NoShowReviewThreshold.Should().Be(RiskAdjustedVectorStrategies.AppsettingsDefaultOptions.NoShowReviewThreshold);
        document.PaymentExpiryRejectThreshold.Should().Be(RiskAdjustedVectorStrategies.AppsettingsDefaultOptions.PaymentExpiryRejectThreshold);
        document.RequestedAt.Should().Be(DomainTestData.CreateReservation().RequestedAt);
        document.Cases.Select(vector => vector.Id).Should().OnlyHaveUniqueItems();
    }

    /// <summary>
    /// Số ca <c>replay-ev-*</c> của <c>RiskAdjustedReplayVectors.json</c>: số đơn (trong <c>replayableBookings</c> = 536) có sự kiện có ngày còn lại sau khi cắt
    /// (T26, <c>tools/evidence/risk_vector_replay.py</c>). File không ghi riêng số này nên khóa bằng hằng: ca bị mất hay sinh thêm khi sửa file thì test đỏ;
    /// sinh lại từ CSV mới thì sửa hằng cùng lúc. G-F (phát lại 15/12) dùng đúng 340 ca này.
    /// </summary>
    private const int ReplayTimedCases = 340;

    /// <summary>
    /// Hai file đối chiếu chỉ dùng bảng thật của appsettings (không bảng tổng hợp) và nền giả; file mẫu đủ 500 + 200 ca, file đơn thật có ca được chấm
    /// và ca bị nâng (không phải một file toàn ca trả nguyên nền); file đơn thật có đúng một ca mỗi đơn replay được.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "UT-18")]
    public void CrossCheckFiles_Cases_UseRealTablesAndCoverScoredPath()
    {
        var sampled = Of(SampledFile);
        var replay = Of(ReplayFile);

        sampled.Cases.Should().HaveCount(700);
        sampled.Cases.Count(vector => vector.History is { Events.Count: > 0 }).Should().Be(200);
        replay.ReplayableBookings.Should().NotBeNull().And.BeGreaterThan(500);
        replay.Cases.Count(vector => !vector.Id.StartsWith("replay-ev-", StringComparison.Ordinal))
            .Should().Be(replay.ReplayableBookings ?? 0, "mọi đơn replay được đều thành một ca không sự kiện");
        replay.Cases.Where(vector => vector.Id.StartsWith("replay-ev-", StringComparison.Ordinal))
            .Should().HaveCount(ReplayTimedCases, "file vector đơn thật hiện hành có đúng số ca kèm sự kiện này (review cuối 6D-C, M-7)")
            .And.OnlyContain(vector => vector.History != null && vector.History.Events.Count > 0);
        replay.Cases.Should().OnlyContain(
            vector => vector.BaseStatus == DecisionStatus.APPROVED && vector.BaseRate == RiskAdjustedVectorStrategies.AppsettingsDefaultOptions.TierRate(vector.Tier),
            "nền giả của đơn thật = mức theo hạng của Default appsettings");
        foreach (var document in new[] { sampled, replay })
        {
            document.SyntheticTables.Should().BeEmpty(document.File);
            document.Cases.Should().OnlyContain(vector => RiskAdjustedVectorStrategies.AppsettingsOptions.Tables.ContainsKey(vector.Table), document.File);
            document.Cases.Should().OnlyContain(vector => vector.BaseSource == "stub", document.File);
            document.Cases.Should().Contain(vector => vector.Expected.Path == "scored" && vector.Expected.Raised, document.File);
            document.Cases.Should().Contain(vector => vector.Expected.Path == "scored" && !vector.Expected.Raised, document.File);
        }
    }

    /// <summary>
    /// Chân dung trong file ca có tên trùng <see cref="CustomerPersonas"/> (một nơi khai báo chân dung, IT-17 dùng lại): hạng, bộ đếm và sự kiện có
    /// ngày (P9 không đến cách 400 ngày, biến thể P9b 1.000 ngày).
    /// </summary>
    [Fact]
    [Trait("CatalogId", "UT-18")]
    public void Vectors_Personas_MatchCustomerPersonas()
    {
        var personas = Of(NamedFile).Cases.Where(vector => vector.Persona is not null).ToList();

        personas.Select(vector => vector.Persona).Distinct().Should().BeEquivalentTo(CustomerPersonas.All.Select(persona => persona.Code));
        personas.Select(vector => vector.Id).Should().Contain(["P9", "P9b"]);
        foreach (var vector in personas)
        {
            var profile = vector.Id switch
            {
                "P9b" => CustomerPersonas.P9(CustomerPersonas.P9bNoShowAgeDays),
                _ when vector.Id.StartsWith("P7-c", StringComparison.Ordinal) => CustomerPersonas.P7(int.Parse(vector.Id["P7-c".Length..], CultureInfo.InvariantCulture)),
                _ => CustomerPersonas.All.Single(persona => persona.Code == vector.Persona).Customer,
            };
            var persona = profile.History ?? throw new InvalidOperationException($"{vector.Persona} phải có lịch sử.");
            var history = vector.History ?? throw new InvalidOperationException($"{vector.Id} phải có lịch sử.");
            var extraExpiry = vector.Id == "P4-fifth-expiry" ? 1 : 0;

            vector.Tier.Should().Be(profile.Tier, vector.Id);
            new[] { history.CompletedCount, history.NoShowCount, history.CancelledCount, history.LateCancelledCount, history.PaymentExpiredCount - extraExpiry }
                .Should().Equal([persona.CompletedCount, persona.NoShowCount, persona.CancelledCount, persona.LateCancelledCount, persona.PaymentExpiredCount], vector.Id);
            history.Events.Select(item => (item.Type, item.OccurredAt)).Should().Equal(persona.Events.Select(item => (item.Type, item.OccurredAt)), vector.Id);
        }
    }
}
