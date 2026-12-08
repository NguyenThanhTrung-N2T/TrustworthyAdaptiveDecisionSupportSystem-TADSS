using FluentAssertions;
using Shared.DecisionContractSDK.DTOs.Decisions;
using TADSS.Application.Decisions;
using TADSS.Application.Shadow;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.UnitTests.Application.Decisions;

/// <summary>
/// UT-17 (K1): <see cref="DecisionService"/> lấy snapshot đúng MỘT lần ở đầu lần đánh giá mới; hoán đổi snapshot giữa các lần gọi hoặc giữa lúc
/// đang đánh giá không đổi quyết định đã định; replay idempotency không dùng snapshot mới; bản ghi mang đúng cột nguồn gốc của snapshot/route.
/// </summary>
public class DecisionServiceSnapshotTests
{
    private static DecisionRequestDto Request() => ContractSamples.DeserializeRequest(ContractSamples.RequestJson);

    /// <summary>Cùng khóa idempotency, snapshot đổi giữa hai lần gọi: lần hai là replay nguyên văn của lần một.</summary>
    [Fact]
    [Trait("CatalogId", "UT-17")]
    public async Task Evaluate_SnapshotSwappedBetweenCallsWithSameKey_ReplaysFirstDecision()
    {
        var holder = new DecisionSnapshotHolder(TestSnapshots.Fixed(0.5m));
        var service = DecisionServiceFactory.Create(holder);
        var first = await service.EvaluateAsync(Request(), "key-1", null, CancellationToken.None);

        holder.Swap(TestSnapshots.Fixed(0.9m));
        var second = await service.EvaluateAsync(Request(), "key-1", null, CancellationToken.None);

        second.Should().BeEquivalentTo(first);
        ContractSamples.Required(second.Deposit).Rate.Should().Be(0.5m);
    }

    /// <summary>Snapshot bị hoán đổi trong lúc strategy đang chạy: request vẫn dùng snapshot đã lấy lúc bắt đầu.</summary>
    [Fact]
    [Trait("CatalogId", "UT-17")]
    public async Task Evaluate_SnapshotSwappedDuringEvaluation_UsesSnapshotTakenAtStart()
    {
        DecisionSnapshotHolder? holder = null;
        var primaryPolicySetId = Guid.NewGuid();
        var replacement = TestSnapshots.Fixed(0.9m, policySetId: Guid.NewGuid());
        holder = new DecisionSnapshotHolder(TestSnapshots.Fixed(0.5m, onEvaluate: () => holder?.Swap(replacement), policySetId: primaryPolicySetId));
        var store = new FakeDecisionAuditStore();

        var result = await DecisionServiceFactory.Create(holder, store).EvaluateAsync(Request(), "key-2", null, CancellationToken.None);

        ContractSamples.Required(result.Deposit).Rate.Should().Be(0.5m);
        holder.Current.Should().BeSameAs(replacement, "việc hoán đổi giữa chừng đã xảy ra thật");
        var record = store.Records.Should().ContainSingle().Subject;
        record.PolicySetId.Should().Be(primaryPolicySetId, "bản ghi mang bộ chính sách của snapshot đã lấy lúc bắt đầu, không phải của snapshot thay thế");
    }

    /// <summary>Việc shadow mang đúng snapshot mà request chính đã dùng, kể cả khi holder đã hoán đổi sang snapshot khác.</summary>
    [Fact]
    [Trait("CatalogId", "UT-17")]
    public async Task Evaluate_SnapshotSwappedDuringEvaluation_ShadowItemCarriesPrimarySnapshot()
    {
        DecisionSnapshotHolder? holder = null;
        var replacement = TestSnapshots.Fixed(0.9m);
        var primary = TestSnapshots.Fixed(0.5m, onEvaluate: () => holder?.Swap(replacement));
        holder = new DecisionSnapshotHolder(primary);
        var shadow = new FakeShadowDispatcher();

        await DecisionServiceFactory.Create(holder, shadow: shadow).EvaluateAsync(Request(), "key-3", null, CancellationToken.None);

        var call = shadow.Calls.Should().ContainSingle().Subject;
        call.Item.Snapshot.Should().BeSameAs(primary);
        holder.Current.Should().BeSameAs(replacement);
    }

    /// <summary>Snapshot chính sách: bản ghi PRIMARY ghi <c>PolicySetId</c> của snapshot và <c>ExperimentId</c>/<c>Arm</c> của route.</summary>
    [Fact]
    [Trait("CatalogId", "UT-17")]
    public async Task Evaluate_PolicySnapshot_RecordsProvenanceColumns()
    {
        var policySetId = Guid.NewGuid();
        var holder = new DecisionSnapshotHolder(TestSnapshots.Fixed(0.5m, policySetId: policySetId, experimentId: "exp-1", arm: "treatment"));
        var store = new FakeDecisionAuditStore();

        await DecisionServiceFactory.Create(holder, store).EvaluateAsync(Request(), "key-4", null, CancellationToken.None);

        var record = store.Records.Should().ContainSingle().Subject;
        record.PolicySetId.Should().Be(policySetId);
        record.ExperimentId.Should().Be("exp-1");
        record.Arm.Should().Be("treatment");
    }

    /// <summary>Snapshot legacy (không bộ chính sách): ba cột nguồn gốc đều <c>null</c>, hành vi cũ giữ nguyên.</summary>
    [Fact]
    [Trait("CatalogId", "UT-17")]
    public async Task Evaluate_LegacyStyleSnapshot_LeavesProvenanceColumnsNull()
    {
        var holder = new DecisionSnapshotHolder(TestSnapshots.Fixed(0.5m));
        var store = new FakeDecisionAuditStore();

        await DecisionServiceFactory.Create(holder, store).EvaluateAsync(Request(), "key-5", null, CancellationToken.None);

        var record = store.Records.Should().ContainSingle().Subject;
        record.PolicySetId.Should().BeNull();
        record.ExperimentId.Should().BeNull();
        record.Arm.Should().BeNull();
    }
}
