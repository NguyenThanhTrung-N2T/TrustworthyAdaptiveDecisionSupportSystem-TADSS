using TADSS.Policy.Conditions;

namespace TADSS.Policy.Routing;

/// <summary>Luật định tuyến: đơn khớp điều kiện đi tới strategy cho trước; luật khớp đầu tiên thắng.</summary>
/// <param name="Name">Tên luật.</param>
/// <param name="When">Điều kiện khớp.</param>
/// <param name="Strategy">Strategy hoặc chính sách đích.</param>
public sealed record RoutingRule(string Name, Condition When, string Strategy);
