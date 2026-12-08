namespace TADSS.Policy.Documents;

/// <summary>Phép điều chỉnh tỷ lệ cọc.</summary>
public enum AdjustmentOperation
{
    /// <summary>Cộng (giá trị trong [−1, 1]).</summary>
    Add = 0,

    /// <summary>Nhân (giá trị trong [0, 10]).</summary>
    Multiply = 1,

    /// <summary>Giảm xuống tối đa bằng giá trị (giá trị trong [0, 1]).</summary>
    CapAt = 2,

    /// <summary>Nâng lên tối thiểu bằng giá trị (giá trị trong [0, 1]).</summary>
    FloorAt = 3
}
