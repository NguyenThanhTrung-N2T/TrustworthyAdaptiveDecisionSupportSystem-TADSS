using TADSS.Application.Options;
using TADSS.Application.Strategies;
using TADSS.Strategies.RiskAdjusted;

namespace TADSS.Runtime.Api.Composition;

/// <summary>
/// G-A (plan 6D-C Mục 3.3, 4.1): khi có luật định tuyến đưa request sang <c>RiskAdjustedDecisionStrategy</c>, bộ đếm của điều kiện
/// <c>HasAdverseHistory</c> (<c>Tadss:Routing:AdverseHistoryCounters</c>, rỗng thì là mặc định) phải trùng <see cref="RiskTable.LossCounters"/>
/// của bảng đang dùng. Application không biết options của strategy nên phép so nằm ở composition root: lệch thì khách bảng coi là có thiệt hại
/// vẫn ở lại Default (mất phần nâng cọc) hoặc khách bảng coi là sạch bị đưa sang RiskAdjusted. Kiểm lúc khởi động (không khởi động khi lệch)
/// và bằng test cấu hình trên <c>appsettings.json</c> + compose deploy; nạp lại nóng của <c>Tadss:Routing</c> không đi qua bước này.
/// </summary>
public static class RiskRoutingConsistency
{
    /// <summary>Tên strategy mà các luật được so (khớp không phân biệt hoa thường như registry).</summary>
    public const string RiskAdjustedStrategyName = nameof(RiskAdjustedDecisionStrategy);

    /// <summary>Bộ đếm định tuyến có hiệu lực (sau mặc định), tên chuẩn, sắp thứ tự ordinal như <see cref="RiskTable.LossCounters"/>.</summary>
    public static IReadOnlyList<string> EffectiveAdverseCounters(StrategyRoutingOptions routing)
    {
        ArgumentNullException.ThrowIfNull(routing);
        var names = routing.AdverseHistoryCounters is { Count: > 0 } configured
            ? configured
            : StrategyRoutingOptions.DefaultAdverseHistoryCounters;

        return Array.AsReadOnly(names
            .Select(name => StrategyRoutingOptions.SupportedAdverseHistoryCounters
                .FirstOrDefault(supported => string.Equals(supported, name, StringComparison.OrdinalIgnoreCase)) ?? name)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray());
    }

    /// <summary>Có luật nào chọn <see cref="RiskAdjustedStrategyName"/> không.</summary>
    public static bool RoutesToRiskAdjusted(StrategyRoutingOptions routing)
    {
        ArgumentNullException.ThrowIfNull(routing);
        return routing.Rules.Any(rule => string.Equals(rule.Strategy, RiskAdjustedStrategyName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Thông báo lệch (nêu khóa cấu hình, hai tập bộ đếm và bảng), hoặc <c>null</c> khi không luật nào chọn RiskAdjusted hay hai tập trùng nhau.
    /// </summary>
    public static string? FindMismatch(StrategyRoutingOptions routing, RiskTable table)
    {
        ArgumentNullException.ThrowIfNull(routing);
        ArgumentNullException.ThrowIfNull(table);
        if (!RoutesToRiskAdjusted(routing))
        {
            return null;
        }

        var routed = EffectiveAdverseCounters(routing);
        if (routed.SequenceEqual(table.LossCounters, StringComparer.Ordinal))
        {
            return null;
        }

        return $"{StrategyRoutingOptions.SectionName}:{nameof(StrategyRoutingOptions.AdverseHistoryCounters)} có hiệu lực ({string.Join(", ", routed)}) "
            + $"khác LossCounters của bảng rủi ro '{table.Id}' ({string.Join(", ", table.LossCounters)}) trong khi có luật định tuyến tới {RiskAdjustedStrategyName}: "
            + $"đặt hai tập trùng nhau (biến môi trường {StrategyRoutingOptions.SectionName.Replace(":", "__", StringComparison.Ordinal)}__AdverseHistoryCounters__N).";
    }

    /// <summary>Kiểm lúc khởi động: lệch thì ném, ứng dụng không khởi động. Registry không có RiskAdjusted thì không có gì để so.</summary>
    /// <exception cref="InvalidOperationException">Bộ đếm định tuyến lệch bộ đếm thiệt hại của bảng đang dùng.</exception>
    public static void EnsureConsistent(StrategyRoutingOptions routing, IStrategyRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(routing);
        ArgumentNullException.ThrowIfNull(registry);
        if (!registry.TryResolve(RiskAdjustedStrategyName, out var registered)
            || registered.Strategy is not RiskAdjustedDecisionStrategy riskAdjusted)
        {
            return;
        }

        if (FindMismatch(routing, riskAdjusted.Table) is { } mismatch)
        {
            throw new InvalidOperationException(mismatch);
        }
    }
}
