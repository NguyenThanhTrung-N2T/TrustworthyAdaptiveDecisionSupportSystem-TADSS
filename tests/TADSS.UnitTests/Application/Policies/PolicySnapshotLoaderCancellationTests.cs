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
/// UT-16: hủy và hết hạn nội bộ của <see cref="PolicySnapshotLoader.LoadAsync"/>. Hủy của CHÍNH caller (tắt ứng dụng), xảy ra giữa lúc đọc nguồn hoặc giữa lúc ghi kho,
/// được lan ra và không đếm kết quả nạp nào; <see cref="OperationCanceledException"/> khi token của caller KHÔNG bị hủy (hết hạn nội bộ của bộ đọc/kho) chỉ là
/// <c>Rejected</c> / <c>PersistenceFailed</c> và không được lan ra. Mọi trường hợp đều giữ nguyên snapshot hiện hành.
/// </summary>
public class PolicySnapshotLoaderCancellationTests
{
    private static PolicySource Valid() => PolicySourceFactory.Minimal();

    private static long TotalReloads(MetricRecorder recorder) => recorder.Sum(TadssMetricNames.PolicyReloads);

    /// <summary>Token đã hủy trước khi nạp: lan ra ngay ở bước chờ khóa, holder giữ nguyên.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_TokenAlreadyCancelled_Propagates()
    {
        using var harness = new PolicyLoaderHarness(Valid());
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var act = () => harness.Loader.LoadAsync(cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        harness.Holder.Current.Should().BeSameAs(harness.LegacySnapshot);
        harness.Reader.ReadCount.Should().Be(0);
    }

    /// <summary>Caller hủy GIỮA lúc đọc nguồn: ngoại lệ hủy lan ra, không thành <c>Rejected</c>, không đếm metric nạp, holder giữ nguyên.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_CancelledWhileReading_PropagatesWithoutCountingOutcome()
    {
        using var harness = new PolicyLoaderHarness(Valid());
        using var recorder = new MetricRecorder(harness.Metrics.Meter);
        using var cancellation = new CancellationTokenSource();
        harness.Reader.OnRead = cancellation.Cancel;
        harness.Reader.Failure = new OperationCanceledException(cancellation.Token);

        var act = () => harness.Loader.LoadAsync(cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        harness.Holder.Current.Should().BeSameAs(harness.LegacySnapshot);
        TotalReloads(recorder).Should().Be(0, "hủy không phải kết quả nạp: không có rejected/persistence_failed");
        harness.Store.Records.Should().BeEmpty();
    }

    /// <summary>Caller hủy GIỮA lúc ghi kho: ngoại lệ hủy lan ra, không thành <c>PersistenceFailed</c>, không đếm metric nạp, holder giữ nguyên.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_CancelledWhilePersisting_PropagatesWithoutCountingOutcome()
    {
        using var harness = new PolicyLoaderHarness(Valid());
        using var recorder = new MetricRecorder(harness.Metrics.Meter);
        using var cancellation = new CancellationTokenSource();
        harness.Store.OnEnsure = cancellation.Cancel;
        harness.Store.Failure = new OperationCanceledException(cancellation.Token);

        var act = () => harness.Loader.LoadAsync(cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        harness.Holder.Current.Should().BeSameAs(harness.LegacySnapshot);
        TotalReloads(recorder).Should().Be(0);
    }

    /// <summary>Bộ đọc tự hết hạn (ném hủy khi token của caller vẫn sống): <c>Rejected</c>, không lan ra, holder giữ nguyên.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ReaderTimesOutInternally_RejectedWithoutPropagating()
    {
        using var harness = new PolicyLoaderHarness(Valid());
        harness.Reader.Failure = new OperationCanceledException("bộ đọc hết hạn nội bộ");

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Rejected);
        harness.Holder.Current.Should().BeSameAs(harness.LegacySnapshot);
    }

    /// <summary>Kho tự hết hạn (ném hủy khi token của caller vẫn sống): <c>PersistenceFailed</c>, không lan ra, holder giữ nguyên.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_StoreTimesOutInternally_PersistenceFailedWithoutPropagating()
    {
        using var harness = new PolicyLoaderHarness(Valid());
        harness.Store.Failure = new OperationCanceledException("kho hết hạn nội bộ");

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.PersistenceFailed);
        harness.Holder.Current.Should().BeSameAs(harness.LegacySnapshot);
    }

    /// <summary>Sau khi lỗi hết hạn nội bộ, lần nạp kế tiếp vẫn chạy được (khóa đã được nhả).</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_AfterInternalTimeout_NextLoadActivates()
    {
        using var harness = new PolicyLoaderHarness(Valid());
        harness.Store.Failure = new PersistenceUnavailableException("kho lỗi", new TimeoutException());
        await harness.Loader.LoadAsync(CancellationToken.None);
        harness.Store.Failure = null;

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Activated);
    }
}
