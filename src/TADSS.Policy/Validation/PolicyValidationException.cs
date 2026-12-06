namespace TADSS.Policy.Validation;

/// <summary>File chính sách không hợp lệ; mang toàn bộ lỗi đã gom được để người sửa thấy hết trong một lần.</summary>
public sealed class PolicyValidationException : Exception
{
    /// <summary>Khởi tạo với danh sách lỗi (ít nhất một).</summary>
    /// <param name="errors">Các lỗi.</param>
    public PolicyValidationException(IReadOnlyList<PolicyValidationError> errors)
        : base(BuildMessage(errors))
    {
        Errors = errors;
    }

    /// <summary>Các lỗi của file.</summary>
    public IReadOnlyList<PolicyValidationError> Errors { get; }

    private static string BuildMessage(IReadOnlyList<PolicyValidationError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        var shown = string.Join("; ", errors.Take(5).Select(error => $"{error.Path}: {error.Message}"));
        return errors.Count > 5
            ? $"File chính sách có {errors.Count} lỗi: {shown}; …"
            : $"File chính sách có {errors.Count} lỗi: {shown}";
    }
}
