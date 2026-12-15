using System.Reflection;
using FluentAssertions;
using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Abstractions.Persistence;
using TADSS.Application.Common;
using TADSS.Strategies.Default;
using TADSS.Strategies.RiskAdjusted;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.UnitTests.Application.Common;

/// <summary>
/// OB-5 (P6-88, plan 6D-C Mục 3.7): metric mức cọc, so sánh PRIMARY / SHADOW và nhãn <c>reason_code</c> có giới hạn của <see cref="TadssMetrics"/>.
/// </summary>
public class TadssMetricsDepositTests
{
    private static DecisionExecutionRecord Approved(ExecutionRole role, decimal rate, string reasonCode = ReasonCodes.TierDeposit) =>
        GovernanceTestData.Execution(Guid.NewGuid(), DecisionStatus.APPROVED, role, reasonCode: reasonCode) with { DepositRate = rate };

    /// <summary>Bản PRIMARY APPROVED: đếm <c>tadss.decisions</c> kèm <c>reason_code</c> và ghi mức cọc với vai <c>PRIMARY</c>.</summary>
    [Fact]
    [Trait("CatalogId", "OB-5")]
    public void RecordExecution_PrimaryApproved_CountsDecisionAndRecordsRate()
    {
        using var metrics = new TadssMetrics();
        using var recorder = new MetricRecorder(metrics.Meter);

        metrics.RecordExecution(Approved(ExecutionRole.PRIMARY, 0.3m));

        recorder.Sum(
            "tadss.decisions",
            ("status", "APPROVED"),
            ("strategy", "DefaultDecisionStrategy"),
            ("execution_type", "AUTOMATED"),
            ("reason_code", "TIER_DEPOSIT")).Should().Be(1);
        recorder.Values(
            "tadss.decision.deposit_rate",
            ("strategy", "DefaultDecisionStrategy"),
            ("role", "PRIMARY"),
            ("execution_type", "AUTOMATED")).Should().Equal(0.3);
    }

    /// <summary>Bản SHADOW không đếm vào <c>tadss.decisions</c> (SC3 đếm bản PRIMARY) nhưng vẫn ghi mức cọc với vai <c>SHADOW</c>.</summary>
    [Fact]
    [Trait("CatalogId", "OB-5")]
    public void RecordExecution_ShadowApproved_RecordsRateOnly()
    {
        using var metrics = new TadssMetrics();
        using var recorder = new MetricRecorder(metrics.Meter);

        metrics.RecordExecution(Approved(ExecutionRole.SHADOW, 0.4356m, "RISK_ADJUSTED_DEPOSIT"));

        recorder.Sum("tadss.decisions").Should().Be(0);
        recorder.Values("tadss.decision.deposit_rate", ("role", "SHADOW")).Should().Equal(0.4356);
    }

    /// <summary>Bản không APPROVED không có mức cọc nên không ghi histogram; bản fallback mang <c>reason_code</c> fallback và <c>execution_type</c> FALLBACK.</summary>
    [Fact]
    [Trait("CatalogId", "OB-5")]
    public void RecordExecution_NeedApprovalAndFallback_ExpectedLabels()
    {
        using var metrics = new TadssMetrics();
        using var recorder = new MetricRecorder(metrics.Meter);

        metrics.RecordExecution(GovernanceTestData.Execution(Guid.NewGuid(), DecisionStatus.NEED_APPROVAL, reasonCode: ReasonCodes.HighValueReview));
        metrics.RecordExecution(Approved(ExecutionRole.PRIMARY, 1m, ReasonCodes.FallbackStrategyTimeout) with
        {
            ExecutionType = ExecutionType.FALLBACK,
            FallbackUsed = true,
        });

        recorder.Sum("tadss.decisions", ("status", "NEED_APPROVAL"), ("reason_code", "HIGH_VALUE_REVIEW")).Should().Be(1);
        recorder.Sum("tadss.decisions", ("execution_type", "FALLBACK"), ("reason_code", "FALLBACK_STRATEGY_TIMEOUT")).Should().Be(1);
        recorder.Values("tadss.decision.deposit_rate").Should().Equal(1.0);
    }

    /// <summary>Mã lý do ngoài tập hữu hạn (kể cả sai hoa thường, rỗng) gom về <c>OTHER</c>, không nổ số chuỗi nhãn.</summary>
    [Theory]
    [Trait("CatalogId", "OB-5")]
    [InlineData("PEAK_HOUR_NEED_APPROVAL")]
    [InlineData("tier_deposit")]
    [InlineData("")]
    [InlineData("REQ-0001-ABC")]
    public void RecordDecision_UnknownReasonCode_BoundedToOther_Theory(string reasonCode)
    {
        using var metrics = new TadssMetrics();
        using var recorder = new MetricRecorder(metrics.Meter);

        metrics.RecordDecision("APPROVED", "DefaultDecisionStrategy", "AUTOMATED", reasonCode);

        recorder.Sum("tadss.decisions", ("reason_code", "OTHER")).Should().Be(1);
        recorder.Sum("tadss.decisions", ("reason_code", reasonCode)).Should().Be(0);
    }

    /// <summary>
    /// Tập mã hữu hạn = mọi hằng của <see cref="ReasonCodes"/> (SDK) + mã riêng của Default và RiskAdjusted, đối chiếu hai chiều với hằng thật
    /// (literal trong Application không được lệch khi strategy đổi mã).
    /// </summary>
    [Fact]
    [Trait("CatalogId", "OB-5")]
    public void KnownReasonCodes_MatchSdkAndStrategyConstants()
    {
        var sdkCodes = typeof(ReasonCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral)
            .Select(field => field.GetRawConstantValue())
            .OfType<string>()
            .ToList();
        string[] strategyCodes =
        [
            DefaultDecisionStrategy.RepeatedPaymentExpiryReasonCode,
            RiskAdjustedDecisionStrategy.RiskAdjustedDepositReasonCode,
        ];

        TadssMetricNames.KnownReasonCodes.Should().BeEquivalentTo(sdkCodes.Concat(strategyCodes));
        TadssMetricNames.KnownReasonCodes.Should().NotContain(TadssMetricNames.ReasonCodeOther);
    }

    /// <summary>So được (cả hai APPROVED): đếm kết quả và ghi chênh lệch; không so được: chỉ đếm, không ghi chênh lệch.</summary>
    [Fact]
    [Trait("CatalogId", "OB-5")]
    public void RecordShadowComparison_DeltaOnlyWhenPresent()
    {
        using var metrics = new TadssMetrics();
        using var recorder = new MetricRecorder(metrics.Meter);

        metrics.RecordShadowComparison("DefaultDecisionStrategy", "RiskAdjustedDecisionStrategy", TadssMetricNames.ComparisonResultHigher, 0.1356);
        metrics.RecordShadowComparison("DefaultDecisionStrategy", "RiskAdjustedDecisionStrategy", TadssMetricNames.ComparisonResultNotComparable, null);

        var pair = new[] { ("primary_strategy", "DefaultDecisionStrategy"), ("shadow_strategy", "RiskAdjustedDecisionStrategy") };
        recorder.Sum("tadss.shadow.comparisons", [.. pair, ("result", "higher")]).Should().Be(1);
        recorder.Sum("tadss.shadow.comparisons", [.. pair, ("result", "not_comparable")]).Should().Be(1);
        recorder.Values("tadss.shadow.deposit_rate_delta", pair).Should().Equal(0.1356);
    }

    /// <summary>Tên instrument, nhãn và giá trị nhãn mới đúng như dashboard và luật cảnh báo đang dùng.</summary>
    [Fact]
    [Trait("CatalogId", "UT-07")]
    public void NewConstants_HaveContractValues()
    {
        TadssMetricNames.DecisionDepositRate.Should().Be("tadss.decision.deposit_rate");
        TadssMetricNames.ShadowComparisons.Should().Be("tadss.shadow.comparisons");
        TadssMetricNames.ShadowDepositRateDelta.Should().Be("tadss.shadow.deposit_rate_delta");
        TadssMetricNames.LabelReasonCode.Should().Be("reason_code");
        TadssMetricNames.LabelRole.Should().Be("role");
        TadssMetricNames.LabelPrimaryStrategy.Should().Be("primary_strategy");
        TadssMetricNames.LabelShadowStrategy.Should().Be("shadow_strategy");
        TadssMetricNames.ComparisonResultHigher.Should().Be("higher");
        TadssMetricNames.ComparisonResultEqual.Should().Be("equal");
        TadssMetricNames.ComparisonResultLower.Should().Be("lower");
        TadssMetricNames.ComparisonResultStatusChanged.Should().Be("status_changed");
        TadssMetricNames.ComparisonResultNotComparable.Should().Be("not_comparable");
        TadssMetricNames.ReasonCodeOther.Should().Be("OTHER");
    }

    /// <summary>Biên mức cọc tăng dần, kết thúc ở 1,0; biên chênh lệch tăng dần, đối xứng quanh 0 và có 0.</summary>
    [Fact]
    [Trait("CatalogId", "OB-5")]
    public void DepositRateBuckets_AscendingAndSymmetric()
    {
        TadssMetricNames.DepositRateBucketBoundaries.Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
        TadssMetricNames.DepositRateBucketBoundaries[^1].Should().Be(1.0);
        TadssMetricNames.DepositRateDeltaBucketBoundaries.Should().BeInAscendingOrder().And.OnlyHaveUniqueItems().And.Contain(0d);
        TadssMetricNames.DepositRateDeltaBucketBoundaries.Select(bound => -bound)
            .Should().BeEquivalentTo(TadssMetricNames.DepositRateDeltaBucketBoundaries);
    }
}
