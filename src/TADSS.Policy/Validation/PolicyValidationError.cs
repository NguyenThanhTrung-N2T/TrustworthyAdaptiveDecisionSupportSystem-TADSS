namespace TADSS.Policy.Validation;

/// <summary>Một lỗi của file chính sách, kèm đường dẫn JSON tới chỗ sai (ví dụ <c>$.approvalGates[1].when.all[0].field</c>).</summary>
/// <param name="Path">Đường dẫn JSON.</param>
/// <param name="Message">Mô tả lỗi cho người sửa file.</param>
public sealed record PolicyValidationError(string Path, string Message);
