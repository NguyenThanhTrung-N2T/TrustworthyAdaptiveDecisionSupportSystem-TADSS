namespace TADSS.Policy.Conditions;

/// <summary>Cách viết toán tử trong file chính sách: <c>== != &lt; &lt;= &gt; &gt;= in notIn between exists</c>.</summary>
public static class CompareOperatorText
{
    private static readonly Dictionary<string, CompareOperator> ByText = new(StringComparer.Ordinal)
    {
        ["=="] = CompareOperator.Eq,
        ["!="] = CompareOperator.Ne,
        ["<"] = CompareOperator.Lt,
        ["<="] = CompareOperator.Le,
        [">"] = CompareOperator.Gt,
        [">="] = CompareOperator.Ge,
        ["in"] = CompareOperator.In,
        ["notIn"] = CompareOperator.NotIn,
        ["between"] = CompareOperator.Between,
        ["exists"] = CompareOperator.Exists
    };

    /// <summary>Đọc toán tử từ chữ (phân biệt hoa thường).</summary>
    /// <param name="text">Chữ trong file.</param>
    /// <param name="op">Toán tử khi đọc được.</param>
    public static bool TryParse(string text, out CompareOperator op)
    {
        ArgumentNullException.ThrowIfNull(text);
        return ByText.TryGetValue(text, out op);
    }

    /// <summary>Toán tử thứ tự, chỉ dùng cho trường số.</summary>
    /// <param name="op">Toán tử.</param>
    public static bool IsNumericOnly(CompareOperator op) =>
        op is CompareOperator.Lt or CompareOperator.Le or CompareOperator.Gt or CompareOperator.Ge or CompareOperator.Between;

    /// <summary>Toán tử được dùng khi so hai trường (<c>ref</c>).</summary>
    /// <param name="op">Toán tử.</param>
    public static bool SupportsRef(CompareOperator op) =>
        op is CompareOperator.Eq or CompareOperator.Ne or CompareOperator.Lt or CompareOperator.Le or CompareOperator.Gt or CompareOperator.Ge;
}
