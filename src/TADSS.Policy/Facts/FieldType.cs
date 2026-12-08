namespace TADSS.Policy.Facts;

/// <summary>Kiểu của một trường trong danh mục trường mà file chính sách được dùng.</summary>
public enum FieldType
{
    /// <summary>Số (tiền, số đếm, giờ, tỷ lệ); so sánh bằng mọi toán tử thứ tự.</summary>
    Number = 0,

    /// <summary>Đúng / sai; chỉ so sánh bằng hoặc khác.</summary>
    Bool = 1,

    /// <summary>Chuỗi (mã enum, tiền tệ, metadata); chỉ so sánh bằng, khác, thuộc tập.</summary>
    Text = 2
}
