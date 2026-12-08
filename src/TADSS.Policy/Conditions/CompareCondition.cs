using TADSS.Policy.Facts;

namespace TADSS.Policy.Conditions;

/// <summary>
/// Điều kiện lá: so một trường với hằng (<paramref name="Values"/>) hoặc với một trường khác (<paramref name="RefField"/>).
/// Số hằng theo toán tử: <c>Exists</c> 0, <c>Between</c> 2, <c>In</c>/<c>NotIn</c> ≥ 1, còn lại 1 (hoặc 0 khi so với trường khác).
/// </summary>
/// <param name="Field">Đường dẫn trường vế trái.</param>
/// <param name="Op">Toán tử.</param>
/// <param name="Values">Các hằng vế phải, cùng kiểu với trường.</param>
/// <param name="RefField">Trường vế phải khi so hai trường (chỉ toán tử thứ tự / bằng / khác), null khi so với hằng.</param>
public sealed record CompareCondition(string Field, CompareOperator Op, IReadOnlyList<FieldValue> Values, string? RefField) : Condition;
