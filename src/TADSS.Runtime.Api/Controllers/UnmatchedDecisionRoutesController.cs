using Microsoft.AspNetCore.Mvc;
using TADSS.Application.Exceptions;

namespace TADSS.Runtime.Api.Controllers;

/// <summary>
/// Đường dẫn quyết định mà không endpoint nào khớp: contract chỉ có một câu trả lời cho "không có quyết định này" là 404 <c>DECISION_NOT_FOUND</c>
/// dạng <c>application/problem+json</c>, không phải 404 rỗng của routing. Hai trường hợp: (1) dưới <c>api/v3/decisions/</c> (điển hình: <c>decisionId</c>
/// không phải GUID nên ràng buộc <c>:guid</c> của route loại); (2) mọi đường dẫn <c>api/v{n}/decisions...</c> của phiên bản contract khác v3 (v1, v2 đã gỡ),
/// kể cả không có đoạn sau. Route catch-all có độ ưu tiên thấp nhất nên không che các route thật; không xuất hiện trong OpenAPI. Không áp cho
/// <c>/api/v3/decisions</c> (không có đoạn sau) nên sai phương thức ở đó vẫn là 405 của routing.
/// </summary>
[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
public class UnmatchedDecisionRoutesController : ControllerBase
{
    /// <summary>Mẫu route của phiên bản contract đã gỡ: <c>v</c> + số, trừ <c>v3</c> (đang dùng).</summary>
    private const string RetiredVersionTemplate = "api/{version:regex(^v(?!3$)\\d+$)}/decisions/{**rest}";

    /// <summary>Mọi phương thức HTTP: không có quyết định nào ứng với đường dẫn này.</summary>
    /// <param name="identifier">Đoạn đường dẫn ngay sau <c>decisions/</c>.</param>
    /// <param name="rest">Phần đường dẫn còn lại (nếu có).</param>
    /// <returns>Không bao giờ trả về: luôn ném <see cref="DecisionNotFoundException"/> để <c>GlobalExceptionHandler</c> dựng 404 problem+json.</returns>
    [Route("api/v3/decisions/{identifier}/{**rest}")]
    [AcceptVerbs("GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS")]
    public IActionResult Unmatched(string identifier, string? rest)
    {
        _ = rest;
        throw new DecisionNotFoundException(identifier);
    }

    /// <summary>Mọi phương thức HTTP trên phiên bản contract đã gỡ: cùng 404 <c>DECISION_NOT_FOUND</c> như đường dẫn không khớp.</summary>
    /// <param name="version">Đoạn phiên bản (<c>v1</c>, <c>v2</c>...).</param>
    /// <param name="rest">Phần đường dẫn sau <c>decisions</c> (nếu có).</param>
    /// <returns>Không bao giờ trả về: luôn ném <see cref="DecisionNotFoundException"/>.</returns>
    [Route(RetiredVersionTemplate)]
    [AcceptVerbs("GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS")]
    public IActionResult RetiredVersion(string version, string? rest)
    {
        throw new DecisionNotFoundException(string.IsNullOrEmpty(rest) ? $"{version}/decisions" : $"{version}/decisions/{rest}");
    }
}
