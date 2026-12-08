using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using TADSS.Application.Common;
using TADSS.Application.Decisions;
using TADSS.Application.Options;
using TADSS.Application.Shadow;
using TADSS.UnitTests.TestDoubles;
using Xunit;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace TADSS.UnitTests.Application.Shadow;

/// <summary>
/// UT-16: khi cờ chính sách bật, snapshot lúc dựng <see cref="ShadowDispatcher"/> có thể còn là snapshot legacy (bộ chính sách nạp sau). Tên strategy shadow chỉ có trong bộ
/// chính sách thì KHÔNG bị từ chối nhầm khi dựng; kiểm tra tên dời sang <see cref="ShadowDispatcher.EnsureShadowStrategyResolvable"/> (gọi sau khi nạp bộ), cùng thông báo lỗi.
/// Cờ tắt thì giữ nguyên hành vi cũ (ném ngay khi dựng).
/// </summary>
public class ShadowDispatcherPolicyModeTests
{
    private const string PolicyStrategy = "smashcourt-mock";

    private static ShadowDispatcher Create(DecisionSnapshotHolder holder, bool policiesEnabled, bool shadowEnabled = true) =>
        new(
            MsOptions.Create(new ShadowOptions { Enabled = shadowEnabled, Strategy = PolicyStrategy }),
            MsOptions.Create(new PolicyOptions { Enabled = policiesEnabled }),
            holder,
            new TadssMetrics(),
            NullLogger<ShadowDispatcher>.Instance);

    /// <summary>Cờ bật, strategy shadow chỉ có sau khi nạp bộ: dựng không ném, kiểm tra sau khi snapshot chính sách vào holder thì qua.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Constructor_PoliciesEnabledAndShadowStrategyOnlyInPolicySnapshot_DefersCheckUntilSnapshotLoaded()
    {
        var holder = new DecisionSnapshotHolder(TestSnapshots.Fixed(0.4m, strategyName: "CSharpOnly"));

        var dispatcher = Create(holder, policiesEnabled: true);
        var beforeLoad = dispatcher.EnsureShadowStrategyResolvable;
        beforeLoad.Should().Throw<InvalidOperationException>().WithMessage($"*{PolicyStrategy}*CSharpOnly*");

        holder.Swap(TestSnapshots.Fixed(0.4m, strategyName: PolicyStrategy, policySetId: Guid.NewGuid()));
        dispatcher.EnsureShadowStrategyResolvable();
    }

    /// <summary>Cờ bật và vẫn không có sau khi nạp: kiểm tra tường minh ném, thông báo nêu tên lạ và danh sách hợp lệ.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void EnsureShadowStrategyResolvable_StillMissing_ThrowsWithKnownList()
    {
        var holder = new DecisionSnapshotHolder(TestSnapshots.Fixed(0.4m, strategyName: "CoSan", policySetId: Guid.NewGuid()));
        var dispatcher = Create(holder, policiesEnabled: true);

        var act = dispatcher.EnsureShadowStrategyResolvable;

        act.Should().Throw<InvalidOperationException>().WithMessage($"*{ShadowOptions.SectionName}:Strategy*{PolicyStrategy}*CoSan*");
    }

    /// <summary>Cờ tắt: giữ hành vi cũ, thiếu strategy thì ném ngay khi dựng.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Constructor_PoliciesDisabledAndShadowStrategyMissing_StillThrowsAtConstruction()
    {
        var holder = new DecisionSnapshotHolder(TestSnapshots.Fixed(0.4m, strategyName: "CSharpOnly"));

        var act = () => Create(holder, policiesEnabled: false);

        act.Should().Throw<InvalidOperationException>().WithMessage($"*{PolicyStrategy}*CSharpOnly*");
    }

    /// <summary>Shadow tắt: kiểm tra tường minh không làm gì, kể cả cờ chính sách bật.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void EnsureShadowStrategyResolvable_ShadowDisabled_NoOp()
    {
        var holder = new DecisionSnapshotHolder(TestSnapshots.Fixed(0.4m, strategyName: "CSharpOnly"));
        var dispatcher = Create(holder, policiesEnabled: true, shadowEnabled: false);

        dispatcher.EnsureShadowStrategyResolvable();
    }
}
