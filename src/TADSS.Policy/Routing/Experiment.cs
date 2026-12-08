using TADSS.Policy.Conditions;

namespace TADSS.Policy.Routing;

/// <summary>Thí nghiệm chia đơn giữa các strategy theo ô băm HMAC (K8); tối đa một thí nghiệm mỗi bộ định tuyến.</summary>
/// <param name="Id">Mã thí nghiệm (ghi vào cột <c>experiment_id</c>).</param>
/// <param name="Salt">Muối của phép băm; đổi muối là chia lại.</param>
/// <param name="HashVersion">Phiên bản phép băm (<see cref="ExperimentBucketer.HashVersion"/>).</param>
/// <param name="Unit">Đơn vị chia nhánh.</param>
/// <param name="When">Điều kiện để đơn tham gia thí nghiệm; null là mọi đơn.</param>
/// <param name="Arms">Các nhánh, đoạn ô không chồng nhau.</param>
public sealed record Experiment(
    string Id,
    string Salt,
    string HashVersion,
    ExperimentUnit Unit,
    Condition? When,
    IReadOnlyList<ExperimentArm> Arms);
