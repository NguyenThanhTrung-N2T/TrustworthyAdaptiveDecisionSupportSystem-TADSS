namespace TADSS.Policy.Facts;

/// <summary>
/// Giá trị của một trường hoặc một hằng trong điều kiện. Đúng một trong <see cref="Number"/>, <see cref="Bool"/>, <see cref="Text"/>
/// có giá trị theo <see cref="Type"/>; cả ba đều null nghĩa là trường không có dữ liệu (ví dụ request không gửi <c>demand</c>).
/// </summary>
/// <param name="Type">Kiểu của giá trị.</param>
/// <param name="Number">Giá trị số khi <see cref="Type"/> là <see cref="FieldType.Number"/>.</param>
/// <param name="Bool">Giá trị đúng / sai khi <see cref="Type"/> là <see cref="FieldType.Bool"/>.</param>
/// <param name="Text">Giá trị chuỗi khi <see cref="Type"/> là <see cref="FieldType.Text"/>.</param>
public readonly record struct FieldValue(FieldType Type, decimal? Number, bool? Bool, string? Text)
{
    /// <summary>Trường không có dữ liệu.</summary>
    public bool IsNull => Number is null && Bool is null && Text is null;

    /// <summary>Giá trị số.</summary>
    /// <param name="value">Số.</param>
    public static FieldValue Of(decimal value) => new(FieldType.Number, value, null, null);

    /// <summary>Giá trị đúng / sai.</summary>
    /// <param name="value">Đúng / sai.</param>
    public static FieldValue Of(bool value) => new(FieldType.Bool, null, value, null);

    /// <summary>Giá trị chuỗi.</summary>
    /// <param name="value">Chuỗi, không null.</param>
    public static FieldValue Of(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(FieldType.Text, null, null, value);
    }

    /// <summary>Giá trị rỗng của một kiểu.</summary>
    /// <param name="type">Kiểu của trường.</param>
    public static FieldValue Null(FieldType type) => new(type, null, null, null);
}
