using TADSS.Application.Routing;
using TADSS.Application.Strategies;

namespace TADSS.Application.Decisions;

/// <summary>
/// Dựng snapshot cho chế độ legacy (cờ chính sách tắt): strategy lấy từ <see cref="IStrategyRegistry"/>, định tuyến qua <see cref="IStrategyRouter"/>
/// (bảng <c>Tadss:Routing</c>, nạp nóng) nên hành vi giống hệt trước khi có snapshot; không có bộ chính sách và thí nghiệm.
/// </summary>
public static class LegacySnapshotFactory
{
    /// <summary>
    /// Dựng snapshot legacy. Định tuyến lười: mỗi request gọi <c>router.Route</c> nên luôn đọc bảng định tuyến hiện hành,
    /// không cần dựng lại snapshot khi bảng đổi.
    /// </summary>
    /// <param name="registry">Danh bạ strategy.</param>
    /// <param name="router">Bộ định tuyến legacy.</param>
    public static DecisionSnapshot Create(IStrategyRegistry registry, IStrategyRouter router)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(router);

        var strategies = registry.All.ToDictionary(registered => registered.Strategy.StrategyName, StringComparer.OrdinalIgnoreCase);
        return new DecisionSnapshot(
            strategies,
            (reservation, _) =>
            {
                var route = router.Route(reservation);
                return new SnapshotRoute(route.Strategy, route.RuleName, ExperimentId: null, Arm: null);
            });
    }
}
