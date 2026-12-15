using FluentAssertions;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Abstractions.Persistence;
using TADSS.Application.Shadow;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Application.Shadow;

/// <summary>
/// OB-5 (P6-88, plan 6D-C Mục 3.7): <see cref="ShadowComparison"/> so bản SHADOW với bản PRIMARY của cùng request đúng năm kết quả
/// <c>higher</c> / <c>equal</c> / <c>lower</c> / <c>status_changed</c> / <c>not_comparable</c>, chênh lệch đúng SHADOW − PRIMARY.
/// </summary>
public class ShadowComparisonTests
{
    private static ShadowPrimarySnapshot Primary(DecisionStatus status, decimal? rate, bool fallbackUsed = false) =>
        new("DefaultDecisionStrategy", status, status, rate, fallbackUsed);

    private static DecisionExecutionRecord Shadow(DecisionStatus status, decimal? rate, bool fallbackUsed = false) =>
        GovernanceTestData.Execution(Guid.NewGuid(), status, ExecutionRole.SHADOW, fallbackUsed: fallbackUsed) with
        {
            StrategyName = "RiskAdjustedDecisionStrategy",
            DepositRate = rate,
        };

    /// <summary>Cả hai APPROVED: so mức cọc và trả chênh lệch SHADOW − PRIMARY (kể cả 0 khi bằng nhau).</summary>
    [Theory]
    [Trait("CatalogId", "OB-5")]
    [InlineData(0.3, 0.4356, "higher", 0.1356)]
    [InlineData(0.3, 0.3, "equal", 0.0)]
    [InlineData(0.5, 0.3, "lower", -0.2)]
    [InlineData(1.0, 0.3, "lower", -0.7)]
    public void Compare_BothApproved_ComparesRates_Theory(double primaryRate, double shadowRate, string expected, double expectedDelta)
    {
        var (result, delta) = ShadowComparison.Compare(
            Primary(DecisionStatus.APPROVED, (decimal)primaryRate),
            Shadow(DecisionStatus.APPROVED, (decimal)shadowRate));

        result.Should().Be(expected);
        delta.Should().NotBeNull();
        delta.GetValueOrDefault().Should().BeApproximately(expectedDelta, 1e-12);
    }

    /// <summary>Khác trạng thái cuối (chính APPROVED, shadow NEED_APPROVAL và ngược lại; REJECTED) ⇒ <c>status_changed</c>, không có chênh lệch.</summary>
    [Theory]
    [Trait("CatalogId", "OB-5")]
    [InlineData(DecisionStatus.APPROVED, DecisionStatus.NEED_APPROVAL)]
    [InlineData(DecisionStatus.NEED_APPROVAL, DecisionStatus.APPROVED)]
    [InlineData(DecisionStatus.APPROVED, DecisionStatus.REJECTED)]
    [InlineData(DecisionStatus.REJECTED, DecisionStatus.NEED_APPROVAL)]
    public void Compare_DifferentStatus_StatusChanged_Theory(DecisionStatus primaryStatus, DecisionStatus shadowStatus)
    {
        var primaryRate = primaryStatus == DecisionStatus.APPROVED ? 0.3m : (decimal?)null;
        var shadowRate = shadowStatus == DecisionStatus.APPROVED ? 0.5m : (decimal?)null;

        var (result, delta) = ShadowComparison.Compare(Primary(primaryStatus, primaryRate), Shadow(shadowStatus, shadowRate));

        result.Should().Be("status_changed");
        delta.Should().BeNull();
    }

    /// <summary>
    /// Cùng trạng thái cuối nhưng khác trạng thái gốc của strategy (chính NEED_APPROVAL bị approval window đổi thành APPROVED 100 %, shadow APPROVED thật)
    /// ⇒ <c>status_changed</c>, không phải <c>lower</c>.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "OB-5")]
    public void Compare_SameFinalStatusDifferentStrategyStatus_StatusChanged()
    {
        var primary = new ShadowPrimarySnapshot("DefaultDecisionStrategy", DecisionStatus.NEED_APPROVAL, DecisionStatus.APPROVED, 1m, FallbackUsed: false);

        ShadowComparison.Compare(primary, Shadow(DecisionStatus.APPROVED, 0.3m)).Result.Should().Be("status_changed");
    }

    /// <summary>Cùng trạng thái không có cọc ⇒ <c>equal</c>, không có chênh lệch.</summary>
    [Theory]
    [Trait("CatalogId", "OB-5")]
    [InlineData(DecisionStatus.NEED_APPROVAL)]
    [InlineData(DecisionStatus.REJECTED)]
    public void Compare_SameStatusWithoutDeposit_Equal_Theory(DecisionStatus status)
    {
        var (result, delta) = ShadowComparison.Compare(Primary(status, null), Shadow(status, null));

        result.Should().Be("equal");
        delta.Should().BeNull();
    }

    /// <summary>
    /// Một trong hai bản là fallback (cọc 100 % do sự cố) ⇒ <c>not_comparable</c>, kể cả khi trạng thái hay mức cọc khác nhau
    /// (nếu không, TADSS chậm sẽ sinh <c>lower</c> / <c>higher</c> / <c>status_changed</c> giả).
    /// </summary>
    [Theory]
    [Trait("CatalogId", "OB-5")]
    [InlineData(true, false, DecisionStatus.APPROVED)]
    [InlineData(false, true, DecisionStatus.APPROVED)]
    [InlineData(true, true, DecisionStatus.APPROVED)]
    [InlineData(true, false, DecisionStatus.NEED_APPROVAL)]
    public void Compare_AnyFallback_NotComparable_Theory(bool primaryFallback, bool shadowFallback, DecisionStatus shadowStatus)
    {
        var shadowRate = shadowStatus == DecisionStatus.APPROVED ? (shadowFallback ? 1m : 0.3m) : (decimal?)null;

        var (result, delta) = ShadowComparison.Compare(
            Primary(DecisionStatus.APPROVED, primaryFallback ? 1m : 0.3m, primaryFallback),
            Shadow(shadowStatus, shadowRate, shadowFallback));

        result.Should().Be("not_comparable");
        delta.Should().BeNull();
    }

    /// <summary>Ảnh chụp lấy đúng strategy, trạng thái, mức cọc và cờ fallback từ bản ghi PRIMARY.</summary>
    [Fact]
    [Trait("CatalogId", "OB-5")]
    public void From_Record_CopiesComparisonFields()
    {
        var record = GovernanceTestData.Execution(Guid.NewGuid(), DecisionStatus.APPROVED, fallbackUsed: true) with { DepositRate = 0.7m };

        ShadowPrimarySnapshot.From(record).Should().Be(
            new ShadowPrimarySnapshot("DefaultDecisionStrategy", DecisionStatus.APPROVED, DecisionStatus.APPROVED, 0.7m, FallbackUsed: true));
    }
}
