using FluentAssertions;
using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using TADSS.Strategies.Default;
using TADSS.Strategies.RiskAdjusted;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.UnitTests.Strategies;

/// <summary>
/// UT-18: hành vi của <see cref="RiskAdjustedDecisionStrategy"/> không phụ thuộc số của bảng — nền ném lỗi thì lỗi lan ra, token hủy được tôn trọng
/// (và chuyển xuống nền), lý do nêu id + SHA-256 của bảng, <c>lastCompletedAt</c> chỉ đổi lý do (không đổi mức cọc), nền đã có
/// <c>riskAssessment</c> mà không bị nâng thì giữ nguyên, kiểm tham số hàm khởi tạo, 1.000 lời gọi song song trên một thực thể cho cùng kết quả
/// như gọi tuần tự. Số kỳ vọng cụ thể nằm ở <see cref="RiskAdjustedDecisionStrategyVectorTests"/>.
/// </summary>
public class RiskAdjustedDecisionStrategyTests
{
    private const string Table = "smashcourt-v1";

    private static Reservation P1Reservation(DateTimeOffset? lastCompletedAt = null) => DomainTestData.CreateReservation(
        customer: DomainTestData.CreateMember(CustomerTier.STANDARD, new CustomerHistory(0, 1, 0, 0, 0, lastCompletedAt)));

    private static StrategyDecision Approved(decimal rate) => StrategyDecision.Approve(rate, ReasonCodes.TierDeposit, [RiskAdjustedVectorStrategies.StubReason]);

    [Fact]
    [Trait("CatalogId", "UT-18")]
    public async Task EvaluateAsync_BaseThrows_PropagatesException()
    {
        var throwing = new DelegateStrategy((_, _, _) => throw new InvalidOperationException("nền lỗi"));
        var faulted = new DelegateStrategy((_, _, _) => Task.FromException<StrategyDecision>(new TimeoutException("nền chậm")));

        var syncThrow = () => RiskAdjustedVectorStrategies.Create(Table, throwing).EvaluateAsync(P1Reservation(), DomainTestData.CreateContext(), CancellationToken.None);
        var asyncThrow = () => RiskAdjustedVectorStrategies.Create(Table, faulted).EvaluateAsync(P1Reservation(), DomainTestData.CreateContext(), CancellationToken.None);

        await syncThrow.Should().ThrowAsync<InvalidOperationException>().WithMessage("nền lỗi");
        await asyncThrow.Should().ThrowAsync<TimeoutException>().WithMessage("nền chậm");
    }

    /// <summary>
    /// Nền vi phạm hợp đồng, trả <c>null</c> (strategy bên thứ ba không bật nullable): ném <see cref="InvalidOperationException"/> nêu tên nền để runtime
    /// lùi về cọc 100 %. <c>Task&lt;StrategyDecision?&gt;</c> và <c>Task&lt;StrategyDecision&gt;</c> là cùng một kiểu lúc chạy nên ép qua <c>object</c>.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "UT-18")]
    public async Task EvaluateAsync_BaseReturnsNull_ThrowsNamingBase()
    {
        var nullResult = (Task<StrategyDecision>)(object)Task.FromResult<StrategyDecision?>(null);
        var stub = new DelegateStrategy((_, _, _) => nullResult, strategyName: "NenTraNull");

        var act = () => RiskAdjustedVectorStrategies.Create(Table, stub).EvaluateAsync(P1Reservation(), DomainTestData.CreateContext(), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*NenTraNull*null*");
    }

    [Fact]
    [Trait("CatalogId", "UT-18")]
    public async Task EvaluateAsync_CancelledToken_ThrowsWithoutCallingBase()
    {
        var stub = RiskAdjustedVectorStrategies.Stub(Approved(0.5m));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var act = () => RiskAdjustedVectorStrategies.Create(Table, stub).EvaluateAsync(P1Reservation(), DomainTestData.CreateContext(), cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        stub.InvocationCount.Should().Be(0);
    }

    [Fact]
    [Trait("CatalogId", "UT-18")]
    public async Task EvaluateAsync_Token_IsPassedToBaseStrategy()
    {
        using var cancellation = new CancellationTokenSource();
        CancellationToken seen = default;
        var stub = new DelegateStrategy((_, _, token) =>
        {
            seen = token;
            cancellation.Cancel();
            token.ThrowIfCancellationRequested();
            return Task.FromResult(Approved(0.5m));
        });

        var act = () => RiskAdjustedVectorStrategies.Create(Table, stub).EvaluateAsync(P1Reservation(), DomainTestData.CreateContext(), cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        seen.Should().Be(cancellation.Token);
    }

    [Fact]
    [Trait("CatalogId", "UT-18")]
    public async Task EvaluateAsync_ReasonsNameTableIdAndSha256()
    {
        var strategy = RiskAdjustedVectorStrategies.Create(Table, RiskAdjustedVectorStrategies.Stub(Approved(0.5m)));

        var decision = await strategy.EvaluateAsync(P1Reservation(), DomainTestData.CreateContext(), CancellationToken.None);

        strategy.Table.ContentSha256.Should().MatchRegex("^[0-9a-f]{64}$");
        decision.Reasons.Should().Contain(line => line.Contains($"bảng {Table} (SHA-256 {strategy.Table.ContentSha256})", StringComparison.Ordinal));
    }

    /// <summary><c>lastCompletedAt</c> chỉ thêm một dòng lý do (giờ chi nhánh), không đổi mức cọc, mã lý do hay <c>riskAssessment</c>.</summary>
    [Fact]
    [Trait("CatalogId", "UT-18")]
    public async Task EvaluateAsync_LastCompletedAt_ChangesReasonsOnly()
    {
        var strategy = RiskAdjustedVectorStrategies.Create(Table, RiskAdjustedVectorStrategies.Stub(Approved(0.5m)));
        var context = DomainTestData.CreateContext();

        var without = await strategy.EvaluateAsync(P1Reservation(), context, CancellationToken.None);
        var with = await strategy.EvaluateAsync(P1Reservation(new DateTimeOffset(2026, 11, 17, 12, 30, 0, TimeSpan.Zero)), context, CancellationToken.None);

        with.DepositRate.Should().Be(without.DepositRate);
        with.ReasonCode.Should().Be(without.ReasonCode);
        with.RiskAssessment.Should().BeEquivalentTo(without.RiskAssessment);
        with.Reasons.Should().Equal([.. without.Reasons, "Lần đến chơi đầy đủ gần nhất: 17/11/2026 19:30 (giờ chi nhánh)."]);
    }

    /// <summary>Nền đã kèm <c>riskAssessment</c> và mức theo rủi ro không cao hơn (nền 100 %): giữ nguyên số liệu giải thích và mã lý do của nền.</summary>
    [Fact]
    [Trait("CatalogId", "UT-18")]
    public async Task EvaluateAsync_NotRaised_KeepsBaseCodeAndRiskAssessment()
    {
        var baseAssessment = new RiskAssessment(1m, 0.1m, 0, 3, null, 0);
        var stub = RiskAdjustedVectorStrategies.Stub(Approved(1m).WithRiskAssessment(baseAssessment));

        var decision = await RiskAdjustedVectorStrategies.Create(Table, stub).EvaluateAsync(P1Reservation(), DomainTestData.CreateContext(), CancellationToken.None);

        decision.DepositRate.Should().Be(1m);
        decision.ReasonCode.Should().Be(ReasonCodes.TierDeposit);
        decision.RiskAssessment.Should().BeSameAs(baseAssessment);
        decision.Reasons[0].Should().Be(RiskAdjustedVectorStrategies.StubReason);
    }

    /// <summary>Nền không phải <c>APPROVED</c> hoặc khách không có thiệt hại: trả đúng đối tượng quyết định của nền.</summary>
    [Theory]
    [Trait("CatalogId", "UT-18")]
    [InlineData(DecisionStatus.REJECTED, 1)]
    [InlineData(DecisionStatus.NEED_APPROVAL, 1)]
    [InlineData(DecisionStatus.APPROVED, 0)]
    public async Task EvaluateAsync_NothingToAdjust_ReturnsBaseInstance(DecisionStatus status, int noShow)
    {
        var baseDecision = status switch
        {
            DecisionStatus.REJECTED => StrategyDecision.Reject("REPEATED_PAYMENT_EXPIRY", ["từ chối"]),
            DecisionStatus.NEED_APPROVAL => StrategyDecision.RequireApproval(ReasonCodes.NoShowHistoryReview, ["cần duyệt"]),
            _ => Approved(0.5m),
        };
        var reservation = DomainTestData.CreateReservation(
            customer: DomainTestData.CreateMember(CustomerTier.STANDARD, new CustomerHistory(4, noShow, 2, 0, 0, null)));

        var decision = await RiskAdjustedVectorStrategies.Create(Table, RiskAdjustedVectorStrategies.Stub(baseDecision))
            .EvaluateAsync(reservation, DomainTestData.CreateContext(), CancellationToken.None);

        decision.Should().BeSameAs(baseDecision);
    }

    [Fact]
    [Trait("CatalogId", "UT-18")]
    public void Constructor_InvalidArguments_Throw()
    {
        var options = RiskAdjustedVectorStrategies.Options(Table);
        var stub = RiskAdjustedVectorStrategies.Stub(Approved(0.5m));

        FluentActions.Invoking(() => new RiskAdjustedDecisionStrategy(options, stub, 0, 5)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new RiskAdjustedDecisionStrategy(options, stub, 2, -1)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new RiskAdjustedDecisionStrategy(RiskAdjustedVectorStrategies.Options("khong-co"), stub, 2, 5))
            .Should().Throw<ArgumentException>().WithMessage("*khong-co*");
        new RiskAdjustedDecisionStrategy(options, stub, 2, 0).Table.Id.Should().Be(Table, "ngưỡng hết hạn thanh toán 0 = tắt, hợp lệ");
    }

    /// <summary>1.000 lời gọi song song trên một thực thể (nhiều ca vector, nền Default thật) cho đúng kết quả của lời gọi tuần tự.</summary>
    [Fact]
    [Trait("CatalogId", "UT-18")]
    public async Task EvaluateAsync_ThousandParallelCalls_EqualSequentialResults()
    {
        var strategy = RiskAdjustedVectorStrategies.Create(Table, new DefaultDecisionStrategy(RiskAdjustedVectorStrategies.AppsettingsDefaultOptions));
        var vectors = RiskAdjustedVectors.Document.Cases.Where(vector => vector.Table == Table && vector.BaseSource == "default").ToList();
        var reservations = Enumerable.Range(0, 1000).Select(index => RiskAdjustedVectorStrategies.Reservation(vectors[index % vectors.Count])).ToList();
        var context = DomainTestData.CreateContext();
        var sequential = new List<StrategyDecision>();
        foreach (var reservation in reservations)
        {
            sequential.Add(await strategy.EvaluateAsync(reservation, context, CancellationToken.None));
        }

        var parallel = await Task.WhenAll(reservations.Select(reservation => Task.Run(() => strategy.EvaluateAsync(reservation, context, CancellationToken.None))));

        vectors.Should().HaveCountGreaterThan(10);
        for (var index = 0; index < reservations.Count; index++)
        {
            parallel[index].Status.Should().Be(sequential[index].Status);
            parallel[index].DepositRate.Should().Be(sequential[index].DepositRate);
            parallel[index].ReasonCode.Should().Be(sequential[index].ReasonCode);
            parallel[index].Reasons.Should().Equal(sequential[index].Reasons);
            parallel[index].RiskAssessment.Should().BeEquivalentTo(sequential[index].RiskAssessment);
        }
    }
}
