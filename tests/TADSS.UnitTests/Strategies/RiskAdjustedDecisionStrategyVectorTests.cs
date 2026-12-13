using System.Globalization;
using FluentAssertions;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Decisions;
using TADSS.Strategies.RiskAdjusted;
using TADSS.UnitTests.TestData;
using Xunit;
using static TADSS.UnitTests.TestData.RiskAdjustedVectors;

namespace TADSS.UnitTests.Strategies;

/// <summary>
/// UT-18: <see cref="RiskAdjustedDecisionStrategy"/> trên mọi ca của <c>RiskAdjustedVectors.json</c> (số kỳ vọng sinh bằng
/// <c>tools/evidence/risk_vectors.py</c>, không viết tay): chân dung P0…P10 (P3 ở hai mức nền, P7 với c = 0…5), ma trận nền
/// <c>APPROVED</c> / <c>REJECTED</c> / <c>NEED_APPROVAL</c> và nền 0 % / 100 %, khách sạch / vãng lai / không lịch sử, chỉ hết hạn thanh toán,
/// chỉ hủy sớm, bộ đếm rất lớn, chạm <c>RHi</c>, p̂ đúng bằng / dưới / trên <c>PLo</c> và <c>PHi</c>, điểm giữa làm tròn 4 chữ số, ranh giới ô
/// đặt trước 7/8, 30/31, 90/91, 180/181 ngày và đơn gửi sau giờ chơi, tiền tệ khác bảng, Z ở mức chặn 50 và ở biên làm tròn; mỗi ca kiểm
/// trạng thái, mức cọc, số tiền cọc, mã lý do, dòng lý do (bảng + SHA-256, p̂, nâng / giữ, Z, "còn bao nhiêu lần") và <c>riskAssessment</c>.
/// Z còn được kiểm bằng cách chạy lại thật Z lần chơi đủ.
/// </summary>
public class RiskAdjustedDecisionStrategyVectorTests
{
    public static TheoryData<string> AllCases => CaseIds;

    public static TheoryData<string> ZReplayCases => new()
    {
        "P1", "P3-peak", "P3-off-peak", "P5", "P7-c0", "P7-c1", "P7-c2", "P7-c3", "P7-c4", "P7-c5", "z-rounding-edge", "z-rounding-edge-settled", "z-cap-50",
        "rounding-midpoint", "P9", "time-gold-400d", "time-mixed", "time-partial-list", "time-same-instant", "time-half-life-1",
        "time-hotel-cancelled",
    };

    private static string Percent(decimal rate) => (rate * 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%";

    [Theory]
    [Trait("CatalogId", "UT-18")]
    [MemberData(nameof(AllCases))]
    public Task EvaluateAsync_Vector_MatchesGeneratedExpectation(string id) => AssertMatchesExpectationAsync(NamedFile, id);

    /// <summary>
    /// Chạy <see cref="RiskAdjustedDecisionStrategy"/> trên ca <paramref name="id"/> của <paramref name="file"/> và so với kỳ vọng Python (trùng tuyệt
    /// đối, không dung sai): trạng thái, mức, tiền cọc, mã lý do, dòng lý do, <c>riskAssessment</c>; dùng chung cho vector đối chiếu (T10).
    /// </summary>
    internal static async Task AssertMatchesExpectationAsync(string file, string id)
    {
        var vector = Get(file, id);
        var expected = vector.Expected;
        var reservation = RiskAdjustedVectorStrategies.Reservation(vector);
        var context = DomainTestData.CreateContext();
        var baseDecision = await RiskAdjustedVectorStrategies.Base(vector).EvaluateAsync(reservation, context, CancellationToken.None);
        var strategy = RiskAdjustedVectorStrategies.Create(vector);

        var decision = await strategy.EvaluateAsync(reservation, context, CancellationToken.None);

        // Nền thật (Default) đúng là nền mà ca khai báo
        baseDecision.Status.Should().Be(vector.BaseStatus);
        baseDecision.DepositRate.Should().Be(vector.BaseRate);

        decision.Status.Should().Be(expected.Status);
        decision.DepositRate.Should().Be(expected.Rate);
        if (expected.Status == DecisionStatus.APPROVED)
        {
            var rate = decision.DepositRate ?? throw new InvalidOperationException("APPROVED phải có mức cọc.");
            new DepositCalculator().Calculate(vector.TotalPrice, rate, vector.Currency).Amount.Should().Be(expected.DepositAmount);
        }

        decision.ReasonCode.Should().Be(expected.Raised ? RiskAdjustedDecisionStrategy.RiskAdjustedDepositReasonCode : baseDecision.ReasonCode);
        switch (expected.Path)
        {
            case "base":
                decision.Reasons.Should().Equal(baseDecision.Reasons);
                decision.RiskAssessment.Should().BeNull();
                break;
            case "currency-skip":
                decision.Reasons.Should().HaveCount(baseDecision.Reasons.Count + 1).And.StartWith(baseDecision.Reasons);
                decision.Reasons[^1].Should().StartWith($"Bỏ qua bảng rủi ro {strategy.Table.Id}: tiền tệ của đơn ({vector.Currency})");
                decision.RiskAssessment.Should().BeNull();
                break;
            case "scored":
                AssertScoredReasons(Of(file), vector, strategy, baseDecision.Reasons, decision);
                break;
            default:
                throw new InvalidOperationException($"{file}, ca {id}: path lạ '{expected.Path}'.");
        }
    }

    /// <summary>
    /// Ca đã chấm: dựng nguyên mọi dòng lý do của hồ sơ rủi ro từ số Python (k / n không chặn, tên ô, p̂, r_risk, mức mới, Z, "còn") rồi so cả
    /// danh sách bằng <c>Equal</c>; chỉ SHA-256 và danh sách bộ đếm thiệt hại lấy từ bảng của strategy (cấu hình, không phải phép tính).
    /// </summary>
    private static void AssertScoredReasons(VectorDocument document, RiskVector vector, RiskAdjustedDecisionStrategy strategy, IReadOnlyList<string> baseReasons, StrategyDecision decision)
    {
        var expected = vector.Expected;
        var baseRate = vector.BaseRate ?? throw new InvalidOperationException("Ca đã chấm phải có mức nền.");
        var p = (expected.CustomerP ?? throw new InvalidOperationException("Ca đã chấm phải có p̂.")).ToString("0.0000", CultureInfo.InvariantCulture);
        var lines = new List<string>
        {
            $"Hồ sơ rủi ro theo bảng {strategy.Table.Id} (SHA-256 {strategy.Table.ContentSha256}): {expected.AdverseTotal} lần thiệt hại " +
                $"({string.Join(" + ", strategy.Table.LossCounters)}) trên {expected.SettledTotal} đơn đã kết thúc, ô đặt trước {expected.LeadCell}, p̂ = {p}.",
        };
        if (expected.Decay is { } decay)
        {
            lines.AddRange(TimeLines(vector, decay, expected.AdverseTotal));
        }

        lines.Add(
            expected.Raised
                ? $"Nâng cọc theo rủi ro: mức nền {Percent(baseRate)} -> mức mới {Percent(expected.Rate ?? 0m)}."
                : $"Giữ mức cọc nền {Percent(baseRate)}: mức theo rủi ro {Percent(expected.RiskRate ?? throw new InvalidOperationException("Ca đã chấm phải có r_risk."))} không cao hơn.");
        if (expected.Raised)
        {
            lines.Add(expected switch
            {
                { CompletionsToBase: { } z } => $"Đến chơi đầy đủ thêm {z} lần nữa thì cọc về mức nền {Percent(baseRate)}.",
                { CompletionsUnreachable: true } => $"Khách đã có lần thiệt hại nên cọc thấp nhất là {Percent(RiskAdjustedVectorStrategies.AppsettingsOptions.RLo)}, " +
                    $"đến chơi đầy đủ thêm bao nhiêu lần cũng không về mức nền {Percent(baseRate)}.",
                _ => $"Cần đến chơi đầy đủ thêm hơn 50 lần nữa thì cọc mới về mức nền {Percent(baseRate)}.",
            });
        }

        // Chỉ các dòng "còn bao nhiêu lần" đang hiện; không có dòng ngày vì lastCompletedAt null
        if (expected.NoShowRemaining is { } noShowLeft)
        {
            lines.Add($"Còn {noShowLeft} lần không đến nữa thì đơn sau phải chờ quản lý duyệt (ngưỡng {document.NoShowReviewThreshold}).");
        }

        if (expected.PaymentExpiryRemaining is { } expiryLeft)
        {
            lines.Add($"Còn {expiryLeft} lần giữ chỗ mà không thanh toán nữa thì đơn sau bị từ chối " +
                $"(ngưỡng {document.PaymentExpiryRejectThreshold} lần và nhiều hơn số lần hoàn tất).");
        }

        decision.Reasons.Should().Equal([.. baseReasons, .. lines]);
        if (!expected.Raised)
        {
            decision.RiskAssessment.Should().BeNull();
            return;
        }

        var assessment = decision.RiskAssessment ?? throw new InvalidOperationException("Bị nâng thì phải có riskAssessment.");
        assessment.BaseDepositRate.Should().Be(baseRate);
        assessment.RiskScore.Should().Be(expected.CustomerP);
        assessment.CompletionsToBaseRate.Should().Be(expected.CompletionsToBase);
        assessment.AdverseCount.Should().Be(expected.AdverseCount);
        assessment.SettledCount.Should().Be(expected.SettledCount);
        assessment.LastAdverseAt.Should().Be(expected.Decay?.LastAdverseAgeMinutes is { } age ? vector.RequestedAt.AddMinutes(-age) : null);
    }

    // Dòng thời gian (T26) dựng từ số Python: lần thiệt hại gần nhất (hoặc mốc sự kiện cũ nhất khi mọi thiệt hại nằm ngoài danh sách) và k sau suy giảm
    private static IEnumerable<string> TimeLines(RiskVector vector, DecayExpectation decay, long? adverseTotal)
    {
        static string Days(long minutes) => minutes / 1440 == 0 ? "dưới 1 ngày" : $"{minutes / 1440} ngày";
        var label = decay.LastAdverseType switch
        {
            CustomerHistoryEventType.NO_SHOW => "không đến",
            CustomerHistoryEventType.LATE_CANCELLED => "hủy muộn",
            CustomerHistoryEventType.CANCELLED => "hủy",
            _ => "?",
        };
        yield return decay.LastAdverseAgeMinutes is { } age
            ? $"Lần {label} gần nhất cách đây {Days(age)}; từ đó đã đến chơi đầy đủ {decay.CompletedSince} lần."
            : $"Lần thiệt hại gần nhất cũ hơn sự kiện cũ nhất được gửi (cách đây {Days(decay.OldestAgeMinutes)}); từ đó đã đến chơi đầy đủ ít nhất {decay.CompletedSince} lần.";
        var halfLife = vector.HalfLifeDays ?? RiskAdjustedVectorStrategies.AppsettingsOptions.HalfLifeDays;
        yield return $"Thiệt hại nhẹ dần theo thời gian (nửa đời {halfLife} ngày): {adverseTotal} lần thiệt hại tính như " +
            $"{decay.WeightedAdverse.ToString("0.0000", CultureInfo.InvariantCulture)} lần.";
    }

    /// <summary>
    /// Z được kiểm bằng cách chạy lại thật: sau Z lần chơi đủ thêm, mức cọc về đúng nền và quyết định là "không nâng" (mã lý do của nền, không
    /// <c>riskAssessment</c>, kể cả khi r_risk chưa làm tròn vẫn cao hơn nền như ca <c>z-rounding-edge</c>); sau Z − 1 lần vẫn còn bị nâng.
    /// </summary>
    [Theory]
    [Trait("CatalogId", "UT-18")]
    [MemberData(nameof(ZReplayCases))]
    public async Task EvaluateAsync_ReplayingZCompletions_ReachesBaseRateExactlyAtZ(string id)
    {
        var vector = Get(id);
        var history = vector.History ?? throw new InvalidOperationException("Ca chạy lại Z phải có lịch sử.");
        var strategy = RiskAdjustedVectorStrategies.Create(vector);
        var baseRate = vector.BaseRate ?? throw new InvalidOperationException("Ca chạy lại Z phải có mức nền.");

        Task<StrategyDecision> After(int extra) => strategy.EvaluateAsync(
            RiskAdjustedVectorStrategies.Reservation(vector, RiskAdjustedVectorStrategies.WithCompleted(history, history.CompletedCount + extra)),
            DomainTestData.CreateContext(), CancellationToken.None);

        var first = await strategy.EvaluateAsync(RiskAdjustedVectorStrategies.Reservation(vector), DomainTestData.CreateContext(), CancellationToken.None);
        var z = first.RiskAssessment?.CompletionsToBaseRate ?? 0;

        var settled = await After(z);

        z.Should().Be(vector.Expected.CompletionsToBase);
        settled.DepositRate.Should().Be(baseRate);
        settled.ReasonCode.Should().NotBe(RiskAdjustedDecisionStrategy.RiskAdjustedDepositReasonCode);
        settled.RiskAssessment.Should().BeNull();
        if (z > 0)
        {
            var before = await After(z - 1);
            before.DepositRate.Should().BeGreaterThan(baseRate);
            before.ReasonCode.Should().Be(RiskAdjustedDecisionStrategy.RiskAdjustedDepositReasonCode);
        }
    }

    /// <summary>Cùng k = 1: hủy muộn nặng như không đến; cùng k khác n (P1, P7): càng nhiều lần chơi đủ, cọc càng thấp.</summary>
    [Fact]
    [Trait("CatalogId", "UT-18")]
    public async Task EvaluateAsync_LateCancelAndNoShow_WeighTheSameAndFrequencyMatters()
    {
        async Task<decimal?> Rate(string id)
        {
            var vector = Get(id);
            return (await RiskAdjustedVectorStrategies.Create(vector)
                .EvaluateAsync(RiskAdjustedVectorStrategies.Reservation(vector), DomainTestData.CreateContext(), CancellationToken.None)).DepositRate;
        }

        (await Rate("late-cancel-1")).Should().Be(await Rate("P1"));
        var p7 = new List<decimal?>();
        foreach (var c in Enumerable.Range(0, 6))
        {
            p7.Add(await Rate($"P7-c{c}"));
        }

        p7.Should().BeInDescendingOrder().And.HaveCount(6);
        p7[0].Should().BeGreaterThan(p7[^1] ?? 0m);
    }
}
