using System.Net;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using TADSS.Application.Common;
using TADSS.IntegrationTests.Infrastructure;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.IntegrationTests.Observability;

/// <summary>
/// OB-5 (P6-88, diễn tập cảnh báo của plan 6D-C Mục 3.7 phần chạy được cục bộ): host thật với <c>appsettings.json</c>, strategy thật, shadow thật. Shadow là
/// <c>MockAlternative</c> (giờ thấp điểm 30 %) cạnh Default (khách STANDARD 50 %): chính Default ⇒ <c>lower</c>; đảo vai (chính <c>MockAlternative</c>, shadow Default)
/// ⇒ <c>higher</c>. Cả hai chiều biểu thức cảnh báo "strategy khác cọc thấp hơn Default" &gt; 0; khách GOLD (Default 30 % = <c>MockAlternative</c> 30 %) ⇒ <c>equal</c>,
/// biểu thức = 0. Phía chịu lỗi (cặp có fallback ⇒ <c>not_comparable</c>, không bắn) nằm ở FI-15.
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class ShadowComparisonAlertDrillTests : RiskAdjustedTestBase
{
    private const string Mock = "MockAlternativeDecisionStrategy";
    private static readonly TimeSpan MetricTimeout = TimeSpan.FromSeconds(10);

    public ShadowComparisonAlertDrillTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    /// <inheritdoc />
    protected override bool UseFakeClock => false;

    /// <summary>Đặt hai vai, gửi một đơn thấp điểm và kiểm kết quả so sánh cùng giá trị của biểu thức cảnh báo.</summary>
    [Theory]
    [Trait("CatalogId", "OB-5")]
    [InlineData("shadow-mock", "STANDARD", Default, Mock, "lower", true)]
    [InlineData("primary-mock", "STANDARD", Mock, Default, "higher", true)]
    [InlineData("shadow-mock", "GOLD", Default, Mock, "equal", false)]
    public async Task PostDecision_ShadowComparison_AlertExpressionFollowsDefaultRole_Theory(
        string phase, string tier, string primary, string shadow, string expectedResult, bool alertFires)
    {
        SetEnvironment(
            ("Tadss__Routing__DefaultStrategy", phase == "primary-mock" ? Mock : Default),
            ("Tadss__Shadow__Enabled", "true"),
            ("Tadss__Shadow__Strategy", phase == "primary-mock" ? Default : Mock),
            ("Tadss__Shadow__SampleRate", "1"));
        using var recorder = new MetricRecorder(Host.Services.GetRequiredService<TadssMetrics>().Meter);

        var response = await PostDecisionAsync(OffPeakRequest(tier), NewKey());

        response.Status.Should().Be(HttpStatusCode.OK);
        response.Result.StrategyName.Should().Be(primary);
        await WaitForComparisonAsync(recorder);
        recorder.Sum(
            TadssMetricNames.ShadowComparisons,
            (TadssMetricNames.LabelPrimaryStrategy, primary),
            (TadssMetricNames.LabelShadowStrategy, shadow),
            (TadssMetricNames.LabelResult, expectedResult)).Should().Be(1);
        (AlertExpression(recorder) > 0).Should().Be(alertFires);
    }

    /// <summary>Biểu thức cảnh báo (plan 6D-C Mục 3.7): chính Default mà <c>lower</c>, hoặc shadow Default mà <c>higher</c>, hoặc <c>status_changed</c>.</summary>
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

    /// <summary>Đơn mẫu hạng <paramref name="tier"/>, bắt đầu 09:00 thứ Hai tuần sau (giờ chi nhánh +07:00, ngoài mọi khung cao điểm mặc định).</summary>
    private static string OffPeakRequest(string tier)
    {
        var local = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).Date.AddDays(7);
        while (local.DayOfWeek != DayOfWeek.Monday)
        {
            local = local.AddDays(1);
        }

        var start = new DateTimeOffset(local.AddHours(9), TimeSpan.FromHours(7));
        return DecisionRequests.Mutated(root =>
        {
            var item = ContractSamples.Object(root["items"]?[0]);
            item["startTime"] = DecisionRequests.Format(start);
            item["endTime"] = DecisionRequests.Format(start.AddHours(2));
            ContractSamples.Object(root["customer"])["tier"] = tier;
        });
    }

    /// <summary>Metric so sánh ghi bất đồng bộ trên worker shadow; chờ (polling, tối đa 10 giây).</summary>
    private static async Task WaitForComparisonAsync(MetricRecorder recorder)
    {
        var deadline = DateTime.UtcNow + MetricTimeout;
        while (recorder.Sum(TadssMetricNames.ShadowComparisons) < 1)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Chưa có lần so sánh shadow nào sau {MetricTimeout.TotalSeconds} giây.");
            }

            await Task.Delay(50);
        }
    }
}
