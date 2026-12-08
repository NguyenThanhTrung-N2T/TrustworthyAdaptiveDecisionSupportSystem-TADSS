using FluentAssertions;
using Microsoft.Extensions.Logging;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Options;
using TADSS.Application.Policies;
using TADSS.Policy.Routing;
using TADSS.Policy.Sets;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.UnitTests.Application.Policies;

/// <summary>
/// UT-16 (K8): đường bí mật chia nhánh qua <see cref="PolicySnapshotLoader"/>. Có <c>experiment</c> trong <c>routing.json</c> và bí mật base64 hợp lệ thì bộ được kích hoạt và
/// đơn được chia nhánh đúng theo HMAC của bí mật ĐÃ GIẢI MÃ; thiếu bí mật thì bộ bị từ chối (giữ bộ cũ); log không bao giờ chứa giá trị bí mật.
/// </summary>
public class PolicySnapshotLoaderExperimentTests
{
    private static readonly byte[] SecretBytes = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();
    private static readonly string SecretBase64 = Convert.ToBase64String(SecretBytes);
    private static readonly DecisionContext Context = DomainTestData.CreateContext();

    private static PolicySource WithExperiment() => PolicySourceFactory.Create(
        new Dictionary<string, string> { ["test-policy.json"] = PolicyTestContext.MinimalJson().ToJsonString() },
        $$"""
        { "schemaVersion": 1, "default": "test-policy", "experiment":
          {{PolicyRoutingTableData.Experiment("customer", arms:
          [
              PolicyRoutingTableData.Arm("low", PolicyLoaderHarness.DefaultCSharp, 0, 5_000, 5_000),
              PolicyRoutingTableData.Arm("high", PolicyLoaderHarness.MockCSharp, 5_000, 10_000, 5_000)
          ])}} }
        """);

    private static PolicyLoaderHarness Harness(string? secret) =>
        new(WithExperiment(), new PolicyOptions { Enabled = true, ExperimentSecret = secret });

    private static Reservation ReservationOf(Guid customerId) =>
        DomainTestData.CreateReservation(customer: new CustomerProfile(
            isGuest: false,
            customerId: customerId,
            tier: CustomerTier.GOLD,
            memberSince: new DateTimeOffset(2025, 3, 14, 8, 0, 0, TimeSpan.FromHours(7)),
            history: null));

    /// <summary>
    /// Bí mật hợp lệ: bộ được kích hoạt và mỗi khách rơi vào nhánh mà HMAC của bí mật đã giải mã (không phải chuỗi base64 thô) chỉ định,
    /// kèm <c>ExperimentId</c>/<c>Arm</c>; cả hai nhánh đều xuất hiện nên kiểm tra không rỗng.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ExperimentWithSecret_ActivatesAndSplitsByDecodedSecret()
    {
        using var harness = Harness(SecretBase64);

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Activated);
        var seenArms = new HashSet<string>();
        for (var index = 0; index < 60; index++)
        {
            var customerId = new Guid(index, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1]);
            var bucket = ExperimentBucketer.Bucket(SecretBytes, "exp-1", "salt-1", customerId.ToString("D"));
            var expectedArm = bucket < 5_000 ? "low" : "high";

            var route = harness.Holder.Current.Route(ReservationOf(customerId), Context);

            route.ExperimentId.Should().Be("exp-1");
            route.Arm.Should().Be(expectedArm, $"khách {index} có ô băm {bucket}");
            route.Strategy.Strategy.StrategyName.Should().Be(expectedArm == "low" ? PolicyLoaderHarness.DefaultCSharp : PolicyLoaderHarness.MockCSharp);
            seenArms.Add(route.Arm ?? string.Empty);
        }

        seenArms.Should().BeEquivalentTo(["low", "high"]);
    }

    /// <summary>Có thí nghiệm mà chưa cấu hình bí mật: <c>Rejected</c>, holder giữ nguyên, kho không bị gọi, Warning nêu thiếu bí mật.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ExperimentWithoutSecret_RejectedAndKeepsSnapshot()
    {
        using var harness = Harness(secret: null);

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Rejected);
        harness.Holder.Current.Should().BeSameAs(harness.LegacySnapshot);
        harness.Store.Records.Should().BeEmpty();
        var warning = harness.Logger.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Warning).Subject;
        warning.Message.Should().Contain("experiment");
    }

    /// <summary>Bí mật không bao giờ xuất hiện trong log (kích hoạt, từ chối vì băm lệch, lỗi kho) hay trong ngoại lệ được ghi.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_WithSecretConfigured_NeverLogsSecretValue()
    {
        using var harness = Harness(SecretBase64);
        await harness.Loader.LoadAsync(CancellationToken.None);
        harness.Reader.Source = PolicySourceFactory.Minimal(manifest => manifest["setVersion"] = "test.other");
        harness.Store.Failure = new InvalidOperationException("kho lỗi");
        await harness.Loader.LoadAsync(CancellationToken.None);
        harness.Reader.Failure = new IOException("hỏng");
        await harness.Loader.LoadAsync(CancellationToken.None);

        harness.Logger.Entries.Should().NotBeEmpty();
        harness.Logger.Entries.Should().OnlyContain(entry =>
            !entry.Message.Contains(SecretBase64, StringComparison.Ordinal)
            && (entry.Exception == null || !entry.Exception.ToString().Contains(SecretBase64, StringComparison.Ordinal)));
    }
}
