using System.Net;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TADSS.Application.Abstractions.Persistence;
using TADSS.Application.Common;
using TADSS.IntegrationTests.Infrastructure;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.IntegrationTests.Policy;

/// <summary>
/// IT-16 (Epic 6D, K7): nạp bộ chính sách lúc khởi động và nạp nóng trên host thật (PostgreSQL + Redis thật, <c>Tadss:Policies:Enabled=true</c>, thư mục tạm chép từ bộ đi kèm image,
/// hẹn giờ gom sự kiện 100 ms, đồng hồ thật): quyết định đầu ghi <c>policy_set_id</c>; ghi đè file chính sách CÙNG manifest mới thì quyết định kế tiếp dùng tỷ lệ mới và id bộ mới trong ≤ 5 giây;
/// file hỏng hoặc file mới chưa sửa manifest (băm lệch) bị <c>Rejected</c> (metric tăng) và bộ cũ vẫn phục vụ; sửa lại thì tự phục hồi; bộ sai hoặc thiếu thư mục lúc khởi động làm host không khởi động.
/// Mọi quan sát đi qua API quyết định thật (<c>POST /api/v2/decisions</c>) và hàng <c>decision_executions</c>, chờ bằng hạn chót chứ không ngủ cố định.
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class PolicyHotReloadTests : DecisionApiTestBase
{
    private const string Default = "smashcourt-default";
    private static readonly TimeSpan ReloadDeadline = TimeSpan.FromSeconds(5);

    // Chép bộ đi kèm image ngay lúc dựng đối tượng: EarlySettings chỉ được đọc ở base.InitializeAsync, sau constructor
    private readonly PolicyTempDirectory _policies = PolicyTempDirectory.CopyShipped();
    private int _requests;

    public PolicyHotReloadTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    /// <inheritdoc />
    protected override bool UseFakeClock => false;

    /// <inheritdoc />
    protected override IEnumerable<KeyValuePair<string, string?>> EarlySettings =>
    [
        new("Tadss:Policies:Enabled", "true"),
        new("Tadss:Policies:Directory", _policies.Path),
        new("Tadss:Policies:ReloadDebounceMs", "100")
    ];

    /// <inheritdoc />
    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        _policies.Dispose();
    }

    /// <summary>Khởi động với bộ hợp lệ: quyết định đầu dùng chính sách của bộ (khách GOLD cọc 30%) và ghi <c>policy_set_id</c> trỏ đúng dòng <c>policy_sets</c> cùng <c>setVersion</c>.</summary>
    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task Startup_ValidSet_FirstDecisionRecordsPolicySetId()
    {
        var decision = await PostGoldDecisionAsync();

        decision.Rate.Should().Be(0.3m);
        decision.StrategyName.Should().Be(Default);
        decision.PolicySetId.Should().NotBeNull();
        await using var db = CreateDbContext();
        var set = await db.PolicySets.AsNoTracking().SingleAsync(row => row.Id == decision.PolicySetId);
        set.SetVersion.Should().Be(_policies.SetVersion());
    }

    /// <summary>Ghi đè file mặc định (GOLD 0,35) rồi manifest mới: trong ≤ 5 giây quyết định mới dùng 0,35 và id bộ mới; bộ cũ vẫn nằm trong <c>policy_sets</c>; gauge báo phiên bản mới.</summary>
    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task Reload_NewDefaultFileWithNewManifest_NextDecisionUsesNewRateAndNewSetId()
    {
        var originalVersion = _policies.SetVersion();
        var first = await PostGoldDecisionAsync();
        using var recorder = new MetricRecorder(Host.Services.GetRequiredService<TadssMetrics>().Meter);

        _policies.WriteGoldRate("0.35");
        _policies.WriteManifest("it-reload.2");
        var reloaded = await WaitForDecisionAsync(decision => decision.Rate == 0.35m);

        first.PolicySetId.Should().NotBeNull();
        reloaded.PolicySetId.Should().NotBeNull().And.NotBe(first.PolicySetId.GetValueOrDefault());
        await using var db = CreateDbContext();
        (await db.PolicySets.AsNoTracking().Select(row => row.SetVersion).ToListAsync())
            .Should().BeEquivalentTo([originalVersion, "it-reload.2"], "bộ cũ không bị xóa (bảng chỉ ghi thêm)");
        recorder.Sum(TadssMetricNames.PolicyReloads, (TadssMetricNames.LabelOutcome, TadssMetricNames.PolicyReloadOutcomeActivated)).Should().BeGreaterThanOrEqualTo(1);
        recorder.ObserveGauge(TadssMetricNames.PolicyActiveSet).Should().ContainSingle().Which.Tags[TadssMetricNames.LabelSetVersion].Should().Be("it-reload.2");
    }

    /// <summary>File chính sách hỏng (không phải JSON) dù manifest băm khớp: <c>Rejected</c> tăng, quyết định vẫn dùng bộ cũ (cùng id, cùng tỷ lệ).</summary>
    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task Reload_BrokenFile_KeepsServingOldSetAndCountsRejected()
    {
        var first = await PostGoldDecisionAsync();
        using var recorder = new MetricRecorder(Host.Services.GetRequiredService<TadssMetrics>().Meter);

        _policies.Write(PolicyTempDirectory.DefaultFile, "{ \"name\": \"smashcourt-default\", broken");
        _policies.WriteManifest("it-broken");
        await WaitForRejectedAsync(recorder);

        var after = await PostGoldDecisionAsync();
        after.Rate.Should().Be(0.3m);
        after.PolicySetId.Should().Be(first.PolicySetId);
        Count(recorder, TadssMetricNames.PolicyReloadOutcomeActivated).Should().Be(0);
        recorder.ObserveGauge(TadssMetricNames.PolicyActiveSet).Should().ContainSingle().Which.Tags[TadssMetricNames.LabelSetVersion].Should().Be(_policies.OriginalSetVersion);
    }

    /// <summary>File hợp lệ mới nhưng manifest chưa sửa: mã băm lệch ⇒ <c>Rejected</c> (đây là lý do duy nhất vì nội dung file hợp lệ), bộ cũ giữ nguyên.</summary>
    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task Reload_NewFileWithoutManifestUpdate_RejectedByShaMismatchKeepsOldSet()
    {
        var first = await PostGoldDecisionAsync();
        using var recorder = new MetricRecorder(Host.Services.GetRequiredService<TadssMetrics>().Meter);

        _policies.WriteGoldRate("0.35");
        await WaitForRejectedAsync(recorder);

        var after = await PostGoldDecisionAsync();
        after.Rate.Should().Be(0.3m, "file mới hợp lệ nhưng chưa được manifest xác nhận");
        after.PolicySetId.Should().Be(first.PolicySetId);
        Count(recorder, TadssMetricNames.PolicyReloadOutcomeActivated).Should().Be(0);
    }

    /// <summary>Sau khi bị từ chối, trả file về nội dung tốt và cập nhật manifest thì tự phục hồi (bộ mới, id mới) mà không khởi động lại.</summary>
    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task Reload_FixedAfterRejection_RecoversWithoutRestart()
    {
        var first = await PostGoldDecisionAsync();
        using var recorder = new MetricRecorder(Host.Services.GetRequiredService<TadssMetrics>().Meter);
        var good = _policies.Read(PolicyTempDirectory.DefaultFile);
        _policies.Write(PolicyTempDirectory.DefaultFile, "{ broken");
        _policies.WriteManifest("it-broken");
        await WaitForRejectedAsync(recorder);

        _policies.Write(PolicyTempDirectory.DefaultFile, good);
        _policies.WriteManifest("it-fixed");

        var recovered = await WaitForDecisionAsync(decision => decision.PolicySetId is not null && decision.PolicySetId != first.PolicySetId);
        recovered.Rate.Should().Be(0.3m);
    }

    /// <summary>Ghi lại đúng nội dung cũ: kết quả <c>Unchanged</c>, không ghi thêm dòng <c>policy_sets</c>, id bộ không đổi.</summary>
    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task Reload_SameContentRewritten_IsUnchangedAndWritesNothing()
    {
        var first = await PostGoldDecisionAsync();
        using var recorder = new MetricRecorder(Host.Services.GetRequiredService<TadssMetrics>().Meter);

        _policies.Write(PolicyTempDirectory.DefaultFile, _policies.Read(PolicyTempDirectory.DefaultFile));
        await WaitUntilAsync(() => Count(recorder, TadssMetricNames.PolicyReloadOutcomeUnchanged) >= 1, "một lần nạp Unchanged");

        (await PostGoldDecisionAsync()).PolicySetId.Should().Be(first.PolicySetId);
        await using var db = CreateDbContext();
        (await db.PolicySets.CountAsync()).Should().Be(1);
    }

    /// <summary>Bộ sai lúc khởi động (file đổi mà manifest chưa sửa): host không khởi động, thông báo nêu thư mục và kết quả.</summary>
    [Fact]
    [Trait("CatalogId", "IT-16")]
    public void Startup_ShaMismatch_HostDoesNotStart()
    {
        _policies.WriteGoldRate("0.35");

        var act = () => CreateApiClient();

        act.Should().Throw<InvalidOperationException>().WithMessage("*không nạp được lúc khởi động*Rejected*");
    }

    /// <summary>Thiếu manifest hoặc cả thư mục: host không khởi động (không chạy ngầm với bộ rỗng hay bộ C#).</summary>
    [Theory]
    [Trait("CatalogId", "IT-16")]
    [InlineData("manifest")]
    [InlineData("directory")]
    public void Startup_MissingManifestOrDirectory_HostDoesNotStart(string missing)
    {
        if (missing == "manifest")
        {
            File.Delete(Path.Combine(_policies.Path, "manifest.json"));
        }
        else
        {
            Directory.Delete(_policies.Path, recursive: true);
        }

        var act = () => CreateApiClient();

        act.Should().Throw<InvalidOperationException>().WithMessage("*không nạp được lúc khởi động*Rejected*");
    }

    /// <summary>
    /// Strategy shadow là một chính sách trong file (<c>smashcourt-mock</c>, chỉ có sau lần nạp lúc khởi động): host phải khởi động (lúc dựng dispatcher snapshot còn là của C#)
    /// và bản <c>SHADOW</c> chạy bằng chính sách đó.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "IT-16")]
    public async Task Startup_ShadowStrategyIsPolicyFile_StartsAndRunsShadowWithIt()
    {
        using var factory = Host.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(ShadowSettings("smashcourt-mock"))));
        using var client = factory.CreateClient();

        var response = await PostDecisionAsync(DecisionRequests.StartingAt(DateTimeOffset.UtcNow.AddDays(30)), NewKey(), client: client);

        response.Status.Should().Be(HttpStatusCode.OK);
        await WaitUntilAsync(
            async () => (await ReadExecutionsAsync()).Any(row => row.Role == ExecutionRole.SHADOW && row.StrategyName == "smashcourt-mock"),
            "bản SHADOW của chính sách");
    }

    /// <summary>Strategy shadow không có trong snapshot sau lần nạp (không phải chính sách, không phải C#): host không khởi động và thông báo nêu tên.</summary>
    [Fact]
    [Trait("CatalogId", "IT-16")]
    public void Startup_ShadowStrategyUnknown_HostDoesNotStart()
    {
        using var factory = Host.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(ShadowSettings("no-such-policy"))));

        var act = () => factory.CreateClient();

        act.Should().Throw<InvalidOperationException>().WithMessage("*no-such-policy*");
    }

    private static KeyValuePair<string, string?>[] ShadowSettings(string strategy) =>
    [
        new("Tadss:Shadow:Enabled", "true"),
        new("Tadss:Shadow:Strategy", strategy),
        new("Tadss:Shadow:SampleRate", "1")
    ];

    private static long Count(MetricRecorder recorder, string outcome) =>
        recorder.Sum(TadssMetricNames.PolicyReloads, (TadssMetricNames.LabelOutcome, outcome));

    private Task WaitForRejectedAsync(MetricRecorder recorder) =>
        WaitUntilAsync(() => Count(recorder, TadssMetricNames.PolicyReloadOutcomeRejected) >= 1, "một lần nạp bị Rejected");

    private async Task<Observed> PostGoldDecisionAsync()
    {
        // Mỗi lần một giờ bắt đầu riêng nên không bao giờ trúng cache của lần trước
        var start = DateTimeOffset.UtcNow.AddDays(30).AddMinutes(30 * Interlocked.Increment(ref _requests));
        var response = await PostDecisionAsync(DecisionRequests.StartingAt(start), NewKey());
        response.Status.Should().Be(HttpStatusCode.OK);
        var result = response.Result;
        var rows = await ReadExecutionsAsync();
        var row = rows.Single(execution => execution.DecisionId == result.DecisionId);
        return new Observed(ContractSamples.Required(result.Deposit).Rate, result.StrategyName, row.PolicySetId);
    }

    private async Task<Observed> WaitForDecisionAsync(Func<Observed, bool> predicate)
    {
        var until = DateTime.UtcNow + ReloadDeadline;
        while (true)
        {
            var observed = await PostGoldDecisionAsync();
            if (predicate(observed))
            {
                return observed;
            }

            if (DateTime.UtcNow > until)
            {
                throw new TimeoutException($"Quyết định không phản ánh bộ mới trong {ReloadDeadline.TotalSeconds:0} giây (tỷ lệ cuối {observed.Rate}).");
            }

            await Task.Delay(100);
        }
    }

    private static Task WaitUntilAsync(Func<bool> condition, string what) => WaitUntilAsync(() => Task.FromResult(condition()), what);

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string what)
    {
        var until = DateTime.UtcNow + ReloadDeadline;
        while (!await condition())
        {
            if (DateTime.UtcNow > until)
            {
                throw new TimeoutException($"Không thấy {what} trong {ReloadDeadline.TotalSeconds:0} giây.");
            }

            await Task.Delay(50);
        }
    }

    private sealed record Observed(decimal Rate, string StrategyName, Guid? PolicySetId);
}
