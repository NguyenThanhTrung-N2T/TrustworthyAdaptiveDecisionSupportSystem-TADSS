using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Shared.DecisionContractSDK.Decisions;
using TADSS.Application.Exceptions;
using TADSS.Application.Policies;
using TADSS.Policy.Sets;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.UnitTests.Application.Policies;

/// <summary>
/// UT-16 (K7): <see cref="PolicySnapshotLoader.LoadAsync"/> trên reader/store giả. Bộ hợp lệ ⇒ <c>Activated</c> (ghi kho TRƯỚC khi hoán đổi);
/// bộ sai, băm lệch, lỗi đọc hay lỗi biên dịch định tuyến ⇒ <c>Rejected</c>; kho lỗi ⇒ <c>PersistenceFailed</c>; cùng nội dung ⇒ <c>Unchanged</c>.
/// Mọi kết quả khác <c>Activated</c> đều giữ nguyên snapshot cũ.
/// </summary>
public class PolicySnapshotLoaderTests
{
    private static PolicySource Valid(string setVersion = "test.1") =>
        PolicySourceFactory.Minimal(manifest => manifest["setVersion"] = setVersion);

    /// <summary>Bộ hợp lệ: <c>Activated</c>, holder mang đúng cột nguồn gốc và có đủ strategy chính sách lẫn strategy C#.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ValidSet_ActivatesAndSwapsSnapshot()
    {
        using var harness = new PolicyLoaderHarness(Valid());

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Activated);
        var record = harness.Store.Records.Should().ContainSingle().Subject;
        var snapshot = harness.Holder.Current;
        snapshot.Should().NotBeSameAs(harness.LegacySnapshot);
        snapshot.PolicySetId.Should().NotBeNull();
        snapshot.PolicySetVersion.Should().Be("test.1");
        snapshot.PolicySetContentSha256.Should().Be(record.ContentSha256);
        snapshot.RoutingVersion.Should().NotBeNullOrEmpty();
        snapshot.Strategies.Keys.Should().BeEquivalentTo(["test-policy", PolicyLoaderHarness.DefaultCSharp, PolicyLoaderHarness.MockCSharp]);
        snapshot.TryResolve("TEST-POLICY", out _).Should().BeTrue("tra theo tên không phân biệt hoa thường");
        snapshot.Strategies["TEST-POLICY"].Strategy.StrategyName.Should().Be("test-policy");
        record.SetVersion.Should().Be("test.1");
        record.ContentJson.Should().Contain("test-policy.json");
        harness.Logger.Entries.Should().Contain(entry => entry.Level == LogLevel.Information);
    }

    /// <summary>Ghi kho phải xảy ra TRƯỚC khi hoán đổi: lúc kho được gọi, holder vẫn giữ snapshot cũ; sau khi nạp mới đổi.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ValidSet_PersistsBeforeSwap()
    {
        using var harness = new PolicyLoaderHarness(Valid());
        var snapshotSeenByStore = default(object);
        harness.Store.OnEnsure = () => snapshotSeenByStore = harness.Holder.Current;

        await harness.Loader.LoadAsync(CancellationToken.None);

        snapshotSeenByStore.Should().BeSameAs(harness.LegacySnapshot, "kho được gọi trước khi snapshot mới được đặt vào holder");
        harness.Holder.Current.Should().NotBeSameAs(harness.LegacySnapshot);
    }

    /// <summary>Snapshot mang <c>policy_set_id</c> đúng bằng id mà kho trả (khóa ngoại của cột nguồn gốc trong audit).</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ValidSet_SnapshotCarriesIdReturnedByStore()
    {
        using var harness = new PolicyLoaderHarness(Valid());

        await harness.Loader.LoadAsync(CancellationToken.None);

        harness.Store.LastId.Should().NotBeNull();
        harness.Holder.Current.PolicySetId.Should().Be(harness.Store.LastId);
    }

    /// <summary>Kho là scoped (DbContext): loader mở một scope mỗi lần ghi và không bao giờ giữ kho trong singleton.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_Activation_OpensOneStoreScopePerLoad()
    {
        using var harness = new PolicyLoaderHarness(Valid("test.1"));

        await harness.Loader.LoadAsync(CancellationToken.None);
        harness.Reader.Source = Valid("test.2");
        await harness.Loader.LoadAsync(CancellationToken.None);

        harness.StoreScopesCreated.Should().Be(2);
    }

    /// <summary>Băm của một file lệch manifest ⇒ <c>Rejected</c>, holder giữ nguyên, kho không bị gọi, log Warning nêu đường dẫn và thông điệp.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ShaMismatch_RejectedAndKeepsSnapshot()
    {
        using var harness = new PolicyLoaderHarness(PolicySourceFactory.Minimal(
            manifest => manifest["policies"] = new JsonArray(new JsonObject { ["path"] = "test-policy.json", ["sha256"] = new string('0', 64) })));

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Rejected);
        harness.Holder.Current.Should().BeSameAs(harness.LegacySnapshot);
        harness.Store.Records.Should().BeEmpty();
        var warning = harness.Logger.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Warning).Subject;
        warning.Message.Should().Contain("manifest.json:$.policies[0].sha256").And.Contain("không khớp");
    }

    /// <summary>Nhiều file sai cùng lúc: log Warning liệt kê đủ MỌI lỗi (không chỉ 5 lỗi đầu của thông báo ngoại lệ).</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_InvalidFiles_RejectedWithEveryErrorLogged()
    {
        var invalid = new Dictionary<string, string>();
        for (var index = 1; index <= 7; index++)
        {
            invalid[$"bad-{index}.json"] = "{}";
        }

        using var harness = new PolicyLoaderHarness(PolicySourceFactory.Create(invalid, PolicySourceFactory.Routing("bad-1")));

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Rejected);
        harness.Holder.Current.Should().BeSameAs(harness.LegacySnapshot);
        var message = harness.Logger.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Warning).Subject.Message;
        for (var index = 1; index <= 7; index++)
        {
            message.Should().Contain($"bad-{index}.json:", $"lỗi của file {index} phải có mặt trong log");
        }
    }

    /// <summary>Reader ném (thiếu manifest, lỗi I/O) ⇒ <c>Rejected</c>, không ném ra ngoài, holder giữ nguyên.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ReaderThrows_RejectedAndKeepsSnapshot()
    {
        using var harness = new PolicyLoaderHarness(Valid());
        harness.Reader.Failure = new FileNotFoundException("manifest.json");

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Rejected);
        harness.Holder.Current.Should().BeSameAs(harness.LegacySnapshot);
        harness.Store.Records.Should().BeEmpty();
        harness.Logger.Entries.Should().Contain(entry => entry.Level == LogLevel.Warning);
    }

    /// <summary>Kho ném ⇒ <c>PersistenceFailed</c>, holder giữ nguyên (không có snapshot trỏ tới bộ chưa ghi được).</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_StoreThrows_PersistenceFailedAndKeepsSnapshot()
    {
        using var harness = new PolicyLoaderHarness(Valid());
        harness.Store.Failure = new PersistenceUnavailableException("kho lỗi", new InvalidOperationException("db"));

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.PersistenceFailed);
        harness.Holder.Current.Should().BeSameAs(harness.LegacySnapshot);
        harness.Logger.Entries.Should().Contain(entry => entry.Level == LogLevel.Warning);
    }

    /// <summary>Lần nạp lại sau khi kho hết lỗi thì kích hoạt bình thường (lỗi kho không "đánh dấu đã nạp").</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_AfterPersistenceFailure_NextLoadActivates()
    {
        using var harness = new PolicyLoaderHarness(Valid());
        harness.Store.Failure = new PersistenceUnavailableException("kho lỗi", new InvalidOperationException("db"));
        await harness.Loader.LoadAsync(CancellationToken.None);

        harness.Store.Failure = null;
        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Activated);
        harness.Holder.Current.PolicySetId.Should().NotBeNull();
    }

    /// <summary>Nạp lần hai cùng nội dung ⇒ <c>Unchanged</c>: snapshot không đổi tham chiếu, kho không bị gọi lại.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_SameContentTwice_UnchangedAndStoreNotCalledAgain()
    {
        using var harness = new PolicyLoaderHarness(Valid());
        await harness.Loader.LoadAsync(CancellationToken.None);
        var activated = harness.Holder.Current;

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Unchanged);
        harness.Holder.Current.Should().BeSameAs(activated);
        harness.Store.Records.Should().ContainSingle("lần hai không ghi kho");
        harness.StoreScopesCreated.Should().Be(1);
    }

    /// <summary>Nội dung đổi hợp lệ ⇒ <c>Activated</c> lần nữa với phiên bản mới; <c>policy_set_id</c> đổi.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ChangedContent_ActivatesNewSet()
    {
        using var harness = new PolicyLoaderHarness(Valid("test.1"));
        await harness.Loader.LoadAsync(CancellationToken.None);
        var firstId = harness.Holder.Current.PolicySetId;
        harness.Reader.Source = Valid("test.2");

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Activated);
        harness.Holder.Current.PolicySetVersion.Should().Be("test.2");
        (harness.Holder.Current.PolicySetId == firstId).Should().BeFalse("bộ mới có policy_set_id mới");
    }

    /// <summary>Bộ hỏng sau một bộ tốt: snapshot tốt được giữ nguyên tham chiếu.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_InvalidSetAfterValid_KeepsPreviousPolicySnapshot()
    {
        using var harness = new PolicyLoaderHarness(Valid("test.1"));
        await harness.Loader.LoadAsync(CancellationToken.None);
        var good = harness.Holder.Current;
        harness.Reader.Source = PolicySourceFactory.Minimal(manifest =>
        {
            manifest["setVersion"] = "test.bad";
            manifest["routing"] = new JsonObject { ["path"] = "routing.json", ["sha256"] = new string('f', 64) };
        });

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Rejected);
        harness.Holder.Current.Should().BeSameAs(good);
    }

    /// <summary>
    /// Builder so tên strategy phân biệt hoa thường còn snapshot tra không phân biệt: một chính sách tên <c>defaultdecisionstrategy</c> qua được builder
    /// nhưng trùng strategy C# trong snapshot. Loader phải coi là <c>Rejected</c> (không ném, không đổi snapshot), không để ngoại lệ thoát ra.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_PolicyNameCollidesCaseInsensitivelyWithCSharpStrategy_RejectedAndKeepsSnapshot()
    {
        var policy = PolicyTestContext.MinimalJson();
        policy["name"] = "defaultdecisionstrategy";
        using var harness = new PolicyLoaderHarness(PolicySourceFactory.Create(
            new Dictionary<string, string> { ["clash.json"] = policy.ToJsonString() },
            PolicySourceFactory.Routing("defaultdecisionstrategy")));

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Rejected);
        harness.Holder.Current.Should().BeSameAs(harness.LegacySnapshot);
        harness.Logger.Entries.Should().Contain(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("defaultdecisionstrategy"));
    }

    /// <summary>Định tuyến có thể trỏ về strategy C# (quay về C# chỉ bằng sửa <c>routing.json</c>): đơn được chọn đúng strategy C# của bộ.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_RoutingPointsAtCSharpStrategy_SnapshotRoutesToIt()
    {
        using var harness = new PolicyLoaderHarness(PolicySourceFactory.Create(
            new Dictionary<string, string> { ["test-policy.json"] = PolicyTestContext.MinimalJson().ToJsonString() },
            PolicySourceFactory.Routing(PolicyLoaderHarness.DefaultCSharp)));

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Activated);
        var reservation = DomainTestData.CreateReservation();
        var route = harness.Holder.Current.Route(reservation, new DecisionContext(new DateTimeOffset(2026, 12, 7, 3, 0, 0, TimeSpan.Zero), DomainTestData.StandardCalendar()));
        route.Strategy.Strategy.StrategyName.Should().Be(PolicyLoaderHarness.DefaultCSharp);
    }
}
