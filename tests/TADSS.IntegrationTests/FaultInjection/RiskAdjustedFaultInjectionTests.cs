using System.Diagnostics;
using System.Net;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Abstractions.Resilience;
using TADSS.Application.Common;
using TADSS.IntegrationTests.Infrastructure;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.IntegrationTests.FaultInjection;

/// <summary>
/// FI-15: lỗi riêng của <c>RiskAdjusted</c> bằng decorator tiêm lỗi do <b>cấu hình</b> (<c>Tadss:Testing:FaultInjection</c>, môi trường <c>Testing</c>,
/// <c>TargetStrategy = RiskAdjustedDecisionStrategy</c>) trên host thật với <c>appsettings.json</c>, bảng thật và đồng hồ thật (timer của Polly). Ngân sách như FI-02
/// (Outer 500, Inner 100, retry 2 × 20 ms). Là PRIMARY (luật <c>HasAdverseHistory</c>) mà ném lỗi hoặc chậm ⇒ <c>APPROVED</c> cọc 100 %, <c>FALLBACK</c>; Default của khách
/// sạch không bị ảnh hưởng. Là SHADOW mà ném lỗi hoặc chậm ⇒ quyết định thật của Default không đổi, không chậm thêm; bản <c>SHADOW</c> là <c>FALLBACK</c> và metric
/// <c>tadss.fallbacks{strategy=RiskAdjustedDecisionStrategy}</c> ghi lỗi. Cả hai chiều, cặp PRIMARY / SHADOW có fallback được đếm <c>not_comparable</c> ở
/// <c>tadss.shadow.comparisons</c> và biểu thức cảnh báo "strategy khác cọc thấp hơn Default" (P6-88, plan 6D-C Mục 3.7) giữ bằng 0.
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class RiskAdjustedFaultInjectionTests : RiskAdjustedTestBase
{
    private const int PipelineBudgetMs = 500;
    private const int InnerTimeoutMs = 100;

    /// <summary>Dung sai thời gian thực của request (ghi audit, HTTP in-process, lập lịch của máy CI) cộng vào ngân sách 500 ms, như FI-02.</summary>
    private const int EndpointToleranceMs = 300;

    /// <summary>Số lần thử lại của pipeline khi tiêm lỗi (<see cref="InjectFault"/>).</summary>
    private const int MaxRetryAttempts = 2;

    /// <summary>
    /// Shadow chậm 2 giây chỉ bị cắt sau ít nhất (1 + <see cref="MaxRetryAttempts"/>) lần inner timeout = 300 ms: pipeline của quyết định thật mà chờ shadow thì
    /// <c>ExecutionTimeMs</c> không dưới mức này. Dùng làm ngưỡng thay cho một mốc tuyệt đối sát inner timeout (100 ms), vốn đỏ ngẫu nhiên khi máy CI chậm
    /// dù pipeline không chờ (review cuối 6D-C, M-4); dung sai so với một lần inner timeout là 2 × <see cref="InnerTimeoutMs"/>.
    /// </summary>
    private const int ShadowCutOffMs = (1 + MaxRetryAttempts) * InnerTimeoutMs;

    private static readonly TimeSpan MetricTimeout = TimeSpan.FromSeconds(10);

    public RiskAdjustedFaultInjectionTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    /// <inheritdoc />
    protected override bool UseFakeClock => false;

    /// <summary>
    /// PRIMARY ném lỗi ⇒ khách P1 nhận <c>APPROVED</c> cọc 100 % / <c>FALLBACK_STRATEGY_EXCEPTION</c> của <c>RiskAdjusted</c>; khách sạch P0 vẫn nhận Default bình thường.
    /// So với shadow Default, cặp này là <c>not_comparable</c> (không phải <c>lower</c> giả) nên cảnh báo không bắn.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "FI-15")]
    public async Task PostDecision_RiskAdjustedPrimaryThrows_FallsBackFullDeposit()
    {
        UsePrimaryPhase();
        InjectFault("Throw");
        using var recorder = new MetricRecorder(Host.Services.GetRequiredService<TadssMetrics>().Meter);
        var body = RiskAdjustedRequests.Of("P1").Body(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow);
        var key = NewKey();

        var response = await PostDecisionAsync(body, key);
        var (clean, _) = await PostPersonaAsync(RiskAdjustedRequests.Of("P0"), requestedAt: DateTimeOffset.UtcNow);

        response.Status.Should().Be(HttpStatusCode.OK);
        response.Result.StrategyName.Should().Be(RiskAdjusted);
        var row = (await ReadExecutionsAsync()).Should().ContainSingle(execution => execution.IdempotencyKey == key).Subject;
        AssertFallbackFullDeposit(response.Result, row, body, ReasonCodes.FallbackStrategyException);
        row.FailureReason.Should().StartWith(FailureReasonPrefixes.StrategyException);
        clean.Result.ExecutionType.Should().Be(ExecutionType.AUTOMATED, "lỗi chỉ tiêm vào RiskAdjusted");
        AssertDefault(clean.Result, RiskAdjustedRequests.Of("P0").Vector);
        await WaitForMetricAsync(() => recorder.Sum(TadssMetricNames.ShadowComparisons) >= 1);
        recorder.Sum(
            TadssMetricNames.ShadowComparisons,
            (TadssMetricNames.LabelPrimaryStrategy, RiskAdjusted),
            (TadssMetricNames.LabelShadowStrategy, Default),
            (TadssMetricNames.LabelResult, TadssMetricNames.ComparisonResultNotComparable)).Should().Be(1, "chỉ P1 có shadow (P0 đi Default, trùng strategy shadow)");
        AlertExpression(recorder).Should().Be(0, "PRIMARY fallback cọc 100 % không được làm cảnh báo bắn");
    }

    /// <summary>PRIMARY chậm 2 giây ⇒ <c>FALLBACK_STRATEGY_TIMEOUT</c> cọc 100 % trong ngân sách 500 ms (audit) và 500 ms + dung sai (thời gian thực); host làm nóng trước phép đo.</summary>
    [Fact]
    [Trait("CatalogId", "FI-15")]
    public async Task PostDecision_RiskAdjustedPrimarySlow_FallsBackWithinBudget()
    {
        UsePrimaryPhase();
        InjectFault("Delay");
        await PostPersonaAsync(RiskAdjustedRequests.Of("P0"), requestedAt: DateTimeOffset.UtcNow);
        var body = RiskAdjustedRequests.Of("P1").Body(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow);
        var key = NewKey();

        var stopwatch = Stopwatch.StartNew();
        var response = await PostDecisionAsync(body, key);
        stopwatch.Stop();

        response.Status.Should().Be(HttpStatusCode.OK);
        response.Result.StrategyName.Should().Be(RiskAdjusted);
        var row = (await ReadExecutionsAsync()).Should().ContainSingle(execution => execution.IdempotencyKey == key).Subject;
        AssertFallbackFullDeposit(response.Result, row, body, ReasonCodes.FallbackStrategyTimeout);
        row.FailureReason.Should().StartWith(FailureReasonPrefixes.StrategyTimeout);
        row.ExecutionTimeMs.Should().BeLessThanOrEqualTo(PipelineBudgetMs);
        stopwatch.ElapsedMilliseconds.Should().BeLessThanOrEqualTo(PipelineBudgetMs + EndpointToleranceMs, "chậm 2 s phải bị cắt trong ngân sách");
    }

    /// <summary>
    /// SHADOW ném lỗi hoặc chậm 2 giây: khách P1 vẫn nhận quyết định Default của file vector (<c>AUTOMATED</c>, không fallback), pipeline của quyết định thật không chờ
    /// shadow (dưới mức shadow chậm bị cắt, 3 × inner timeout) và request không chậm thêm; mỗi request (làm nóng + đo) có một bản <c>SHADOW</c> <c>FALLBACK</c> cọc 100 % của <c>RiskAdjusted</c>,
    /// metric fallback ghi đúng lý do cho <c>RiskAdjusted</c> (không cho Default), metric shadow ghi đủ số việc và cả hai cặp là <c>not_comparable</c>.
    /// </summary>
    [Theory]
    [Trait("CatalogId", "FI-15")]
    [InlineData("Throw", ReasonCodes.FallbackStrategyException, TadssMetricNames.FallbackReasonException)]
    [InlineData("Delay", ReasonCodes.FallbackStrategyTimeout, TadssMetricNames.FallbackReasonTimeout)]
    public async Task PostDecision_RiskAdjustedShadowFails_PrimaryUnchangedAndMetricRecorded_Theory(string profile, string reasonCode, string metricReason)
    {
        UseShadowPhase();
        InjectFault(profile);
        using var recorder = new MetricRecorder(Host.Services.GetRequiredService<TadssMetrics>().Meter);
        await PostPersonaAsync(RiskAdjustedRequests.Of("P0"), requestedAt: DateTimeOffset.UtcNow);
        var persona = RiskAdjustedRequests.Of("P1");
        var key = NewKey();

        var stopwatch = Stopwatch.StartNew();
        var response = await PostDecisionAsync(persona.Body(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow), key);
        stopwatch.Stop();

        response.Status.Should().Be(HttpStatusCode.OK);
        AssertDefault(response.Result, persona.Vector);
        response.Result.ExecutionType.Should().Be(ExecutionType.AUTOMATED);
        response.Result.FallbackUsed.Should().BeFalse("lỗi của shadow không lan sang quyết định thật");
        stopwatch.ElapsedMilliseconds.Should().BeLessThanOrEqualTo(PipelineBudgetMs + EndpointToleranceMs);
        var primary = (await ReadExecutionsAsync()).Should().ContainSingle(execution => execution.IdempotencyKey == key).Subject;
        primary.ExecutionTimeMs.Should().BeLessThan(ShadowCutOffMs, "pipeline của quyết định thật không chờ shadow");

        var shadows = await WaitForShadowAsync(count: 2);
        shadows.Should().HaveCount(2).And.OnlyContain(row =>
            row.StrategyName == RiskAdjusted && row.ExecutionType == ExecutionType.FALLBACK && row.DepositRate == 1m && row.ReasonCode == reasonCode);
        if (profile == "Delay")
        {
            // Ngưỡng trên phân biệt được: chính bản shadow chậm mất ít nhất ngần ấy thời gian
            shadows.Should().OnlyContain(row => row.ExecutionTimeMs >= ShadowCutOffMs);
        }
        await WaitForMetricAsync(() => recorder.Sum(TadssMetricNames.ShadowComparisons) >= 2);
        recorder.Sum(TadssMetricNames.ShadowExecutions, (TadssMetricNames.LabelOutcome, TadssMetricNames.ShadowOutcomeRecorded)).Should().Be(2);
        recorder.Sum(TadssMetricNames.Fallbacks, (TadssMetricNames.LabelStrategy, RiskAdjusted), (TadssMetricNames.LabelReason, metricReason)).Should().Be(2);
        recorder.Sum(TadssMetricNames.Fallbacks, (TadssMetricNames.LabelStrategy, Default)).Should().Be(0);
        recorder.Sum(
            TadssMetricNames.ShadowComparisons,
            (TadssMetricNames.LabelPrimaryStrategy, Default),
            (TadssMetricNames.LabelShadowStrategy, RiskAdjusted),
            (TadssMetricNames.LabelResult, TadssMetricNames.ComparisonResultNotComparable)).Should().Be(2, "shadow fallback cọc 100 % không so được");
        AlertExpression(recorder).Should().Be(0);
    }

    /// <summary>
    /// Biểu thức của cảnh báo "strategy khác cọc thấp hơn Default" (plan 6D-C Mục 3.7) tính trên số đo trong test: chính Default mà shadow <c>lower</c>,
    /// hoặc shadow Default mà <c>higher</c>, hoặc <c>status_changed</c>; <c>not_comparable</c> không tính.
    /// </summary>
    private static long AlertExpression(MetricRecorder recorder) =>
        recorder.Sum(
            TadssMetricNames.ShadowComparisons,
            (TadssMetricNames.LabelPrimaryStrategy, Default),
            (TadssMetricNames.LabelResult, TadssMetricNames.ComparisonResultLower))
        + recorder.Sum(
            TadssMetricNames.ShadowComparisons,
            (TadssMetricNames.LabelShadowStrategy, Default),
            (TadssMetricNames.LabelResult, TadssMetricNames.ComparisonResultHigher))
        + recorder.Sum(TadssMetricNames.ShadowComparisons, (TadssMetricNames.LabelResult, TadssMetricNames.ComparisonResultStatusChanged));

    /// <summary>Bật tiêm lỗi <paramref name="profile"/> chỉ cho <c>RiskAdjusted</c>, cùng ngân sách chịu lỗi của FI-02.</summary>
    private void InjectFault(string profile) => SetEnvironment(
        ("Tadss__Testing__FaultInjection__Enabled", "true"),
        ("Tadss__Testing__FaultInjection__Profile", profile),
        ("Tadss__Testing__FaultInjection__DelayMs", "2000"),
        ("Tadss__Testing__FaultInjection__TargetStrategy", RiskAdjusted),
        ("Tadss__Resilience__OuterTimeoutMs", PipelineBudgetMs.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ("Tadss__Resilience__InnerTimeoutMs", InnerTimeoutMs.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ("Tadss__Resilience__MaxRetryAttempts", MaxRetryAttempts.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        ("Tadss__Resilience__RetryBaseDelayMs", "20"));

    /// <summary>Metric shadow được ghi ngay sau khi lưu bản <c>SHADOW</c>; chờ (polling, tối đa 10 giây) để không đua với worker.</summary>
    private static async Task WaitForMetricAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + MetricTimeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Metric shadow chưa đủ sau {MetricTimeout.TotalSeconds} giây.");
            }

            await Task.Delay(50);
        }
    }
}
