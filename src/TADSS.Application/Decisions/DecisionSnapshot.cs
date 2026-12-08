using System.Diagnostics.CodeAnalysis;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using TADSS.Application.Strategies;

namespace TADSS.Application.Decisions;

/// <summary>
/// Ảnh chụp bất biến của cách runtime chọn và chạy strategy: tập strategy tra theo tên, hàm định tuyến và (khi có) bộ chính sách đang hiệu lực.
/// Một request lấy snapshot một lần (K1) nên nạp lại cấu hình giữa chừng không làm request đổi strategy hay bộ chính sách; shadow dùng cùng snapshot với primary.
/// <para>
/// Snapshot legacy (<see cref="LegacySnapshotFactory"/>) có các trường bộ chính sách là <c>null</c> và định tuyến qua <c>IStrategyRouter</c>.
/// </para>
/// </summary>
public sealed class DecisionSnapshot
{
    private readonly Func<Reservation, DecisionContext, SnapshotRoute> _route;

    /// <summary>Dựng snapshot; từ điển strategy được sao chép (không phân biệt hoa thường) nên người gọi sửa từ điển gốc không ảnh hưởng snapshot.</summary>
    /// <param name="strategies">Mọi strategy mà <paramref name="route"/> có thể trả, và shadow có thể phân giải, theo tên.</param>
    /// <param name="route">Hàm định tuyến thuần, an toàn đa luồng; chạy cho từng request.</param>
    /// <param name="policySetId">Bộ chính sách (<c>policy_sets.id</c>); <c>null</c> khi không đi qua bộ chính sách.</param>
    /// <param name="policySetVersion">Phiên bản bộ chính sách (nhãn người đọc); <c>null</c> khi không có bộ chính sách.</param>
    /// <param name="policySetContentSha256">Mã băm nội dung bộ chính sách; <c>null</c> khi không có bộ chính sách.</param>
    /// <param name="routingVersion">Phiên bản bảng định tuyến của bộ chính sách; <c>null</c> khi không có.</param>
    public DecisionSnapshot(
        IReadOnlyDictionary<string, RegisteredStrategy> strategies,
        Func<Reservation, DecisionContext, SnapshotRoute> route,
        Guid? policySetId = null,
        string? policySetVersion = null,
        string? policySetContentSha256 = null,
        string? routingVersion = null)
    {
        ArgumentNullException.ThrowIfNull(strategies);
        _route = route ?? throw new ArgumentNullException(nameof(route));
        Strategies = new Dictionary<string, RegisteredStrategy>(strategies, StringComparer.OrdinalIgnoreCase);
        PolicySetId = policySetId;
        PolicySetVersion = policySetVersion;
        PolicySetContentSha256 = policySetContentSha256;
        RoutingVersion = routingVersion;
    }

    /// <summary>Strategy của snapshot theo tên (không phân biệt hoa thường); thứ tự duyệt không được bảo đảm, nơi cần liệt kê tên thì tự sắp xếp.</summary>
    public IReadOnlyDictionary<string, RegisteredStrategy> Strategies { get; }

    /// <summary>Bộ chính sách đang hiệu lực; <c>null</c> với snapshot legacy.</summary>
    public Guid? PolicySetId { get; }

    /// <summary>Phiên bản bộ chính sách; <c>null</c> với snapshot legacy.</summary>
    public string? PolicySetVersion { get; }

    /// <summary>Mã băm nội dung bộ chính sách; <c>null</c> với snapshot legacy.</summary>
    public string? PolicySetContentSha256 { get; }

    /// <summary>Phiên bản bảng định tuyến; <c>null</c> với snapshot legacy.</summary>
    public string? RoutingVersion { get; }

    /// <summary>Định tuyến một request bằng hàm truyền lúc dựng.</summary>
    /// <param name="reservation">Reservation đã dựng từ request.</param>
    /// <param name="context">Ngữ cảnh đánh giá của request (mốc <c>nowUtc</c> và lịch cao điểm).</param>
    public SnapshotRoute Route(Reservation reservation, DecisionContext context) => _route(reservation, context);

    /// <summary>Tìm strategy theo tên, không phân biệt hoa thường; tên rỗng hoặc không có trong snapshot thì trả <c>false</c> (không ném).</summary>
    /// <param name="name">Tên strategy.</param>
    /// <param name="strategy">Strategy tìm được.</param>
    public bool TryResolve(string name, [NotNullWhen(true)] out RegisteredStrategy? strategy)
    {
        if (string.IsNullOrEmpty(name))
        {
            strategy = null;
            return false;
        }

        return Strategies.TryGetValue(name, out strategy);
    }
}
