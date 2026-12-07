using TADSS.Policy.Documents;
using TADSS.Policy.Routing;

namespace TADSS.Policy.Sets;

/// <summary>
/// Một bộ chính sách đã qua đủ bốn bước kiểm (K7): manifest, định tuyến, các chính sách, và nội dung để lưu <c>policy_sets</c> (tái lập).
/// </summary>
/// <param name="SetVersion">Phiên bản của bộ.</param>
/// <param name="ContentSha256">SHA-256 của manifest (manifest đã chứa băm của mọi file nên đại diện cho cả bộ).</param>
/// <param name="RoutingSha256">SHA-256 của file định tuyến.</param>
/// <param name="Manifest">Manifest.</param>
/// <param name="Routing">Định tuyến.</param>
/// <param name="Policies">Các chính sách theo thứ tự trong manifest.</param>
/// <param name="ContentJson">JSON <c>{ "manifest": "&lt;nguyên văn&gt;", "files": { "&lt;tên&gt;": "&lt;nguyên văn&gt;" } }</c>; băm lại nguyên văn cho đúng các băm trên.</param>
public sealed record PolicySet(
    string SetVersion,
    string ContentSha256,
    string RoutingSha256,
    PolicyManifest Manifest,
    RoutingDocument Routing,
    IReadOnlyList<PolicyDocument> Policies,
    string ContentJson);
