using FluentAssertions;
using TADSS.Application.Common;
using TADSS.Application.Exceptions;
using TADSS.Application.Policies;
using TADSS.Policy.Sets;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.UnitTests.Application.Policies;

/// <summary>
/// UT-16 (OB-5): metric của bộ nạp chính sách. <c>tadss.policy.reloads{outcome}</c> đếm mỗi lần nạp theo kết quả;
/// <c>tadss.policy.active_set{set_version}</c> là gauge = 1 cho đúng bộ đang hiệu lực (không phát khi chưa có bộ nào).
/// </summary>
public class PolicyMetricsTests
{
    private static PolicySource Valid(string version = "test.1") => PolicySourceFactory.Minimal(manifest => manifest["setVersion"] = version);

    private static long Reloads(string outcome, MetricRecorder recorder) =>
        recorder.Sum(TadssMetricNames.PolicyReloads, (TadssMetricNames.LabelOutcome, outcome));

    /// <summary>Tên instrument và nhãn khớp hằng khai báo; instrument có trong danh sách OB-1.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Names_AreDeclaredOnce()
    {
        TadssMetricNames.PolicyReloads.Should().Be("tadss.policy.reloads");
        TadssMetricNames.PolicyActiveSet.Should().Be("tadss.policy.active_set");
        TadssMetricNames.LabelSetVersion.Should().Be("set_version");
        TadssMetricNames.AllInstrumentNames.Should().Contain([TadssMetricNames.PolicyReloads, TadssMetricNames.PolicyActiveSet]);
    }

    /// <summary>Mỗi kết quả nạp tăng đúng một lần counter với đúng nhãn.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task Reloads_EachOutcome_CountedWithLabel()
    {
        using var harness = new PolicyLoaderHarness(Valid());
        using var recorder = new MetricRecorder(harness.Metrics.Meter);

        await harness.Loader.LoadAsync(CancellationToken.None);
        await harness.Loader.LoadAsync(CancellationToken.None);
        harness.Reader.Failure = new IOException("hỏng");
        await harness.Loader.LoadAsync(CancellationToken.None);
        harness.Reader.Failure = null;
        harness.Reader.Source = Valid("test.2");
        harness.Store.Failure = new PersistenceUnavailableException("kho lỗi", new InvalidOperationException("db"));
        await harness.Loader.LoadAsync(CancellationToken.None);

        Reloads(TadssMetricNames.PolicyReloadOutcomeActivated, recorder).Should().Be(1);
        Reloads(TadssMetricNames.PolicyReloadOutcomeUnchanged, recorder).Should().Be(1);
        Reloads(TadssMetricNames.PolicyReloadOutcomeRejected, recorder).Should().Be(1);
        Reloads(TadssMetricNames.PolicyReloadOutcomePersistenceFailed, recorder).Should().Be(1);
    }

    /// <summary>Gauge không phát số đo khi chưa có bộ nào; sau khi kích hoạt phát một số đo bằng 1 mang phiên bản; bộ bị từ chối không đổi nó; bộ mới thay thế hẳn.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ActiveSet_TracksOnlyTheActivatedSet()
    {
        using var harness = new PolicyLoaderHarness(Valid("test.1"));
        using var recorder = new MetricRecorder(harness.Metrics.Meter);
        recorder.ObserveGauge(TadssMetricNames.PolicyActiveSet).Should().BeEmpty("chưa nạp bộ nào");

        await harness.Loader.LoadAsync(CancellationToken.None);
        var first = recorder.ObserveGauge(TadssMetricNames.PolicyActiveSet).Should().ContainSingle().Subject;
        first.Value.Should().Be(1);
        first.Tags[TadssMetricNames.LabelSetVersion].Should().Be("test.1");

        harness.Reader.Failure = new IOException("hỏng");
        await harness.Loader.LoadAsync(CancellationToken.None);
        recorder.ObserveGauge(TadssMetricNames.PolicyActiveSet).Should().ContainSingle().Which.Tags[TadssMetricNames.LabelSetVersion].Should().Be("test.1");

        harness.Reader.Failure = null;
        harness.Reader.Source = Valid("test.2");
        await harness.Loader.LoadAsync(CancellationToken.None);
        recorder.ObserveGauge(TadssMetricNames.PolicyActiveSet).Should().ContainSingle().Which.Tags[TadssMetricNames.LabelSetVersion].Should().Be("test.2");
    }

    /// <summary>Đặt lại bộ đang hiệu lực về <c>null</c> thì gauge ngừng phát.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void ActiveSet_ReplacedWithNull_StopsEmitting()
    {
        using var metrics = new TadssMetrics();
        using var recorder = new MetricRecorder(metrics.Meter);
        metrics.ReplaceActivePolicySet("v1");
        recorder.ObserveGauge(TadssMetricNames.PolicyActiveSet).Should().ContainSingle();

        metrics.ReplaceActivePolicySet(null);

        recorder.ObserveGauge(TadssMetricNames.PolicyActiveSet).Should().BeEmpty();
    }
}
