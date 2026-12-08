namespace TADSS.Policy.Conditions;

/// <summary>Toán tử so sánh của điều kiện lá.</summary>
public enum CompareOperator
{
    /// <summary>Bằng.</summary>
    Eq = 0,

    /// <summary>Khác.</summary>
    Ne = 1,

    /// <summary>Nhỏ hơn (chỉ trường số).</summary>
    Lt = 2,

    /// <summary>Nhỏ hơn hoặc bằng (chỉ trường số).</summary>
    Le = 3,

    /// <summary>Lớn hơn (chỉ trường số).</summary>
    Gt = 4,

    /// <summary>Lớn hơn hoặc bằng (chỉ trường số).</summary>
    Ge = 5,

    /// <summary>Thuộc một tập hằng.</summary>
    In = 6,

    /// <summary>Không thuộc tập hằng.</summary>
    NotIn = 7,

    /// <summary>Nằm trong đoạn [a, b] gồm hai đầu (chỉ trường số).</summary>
    Between = 8,

    /// <summary>Trường có dữ liệu (khác null).</summary>
    Exists = 9
}
