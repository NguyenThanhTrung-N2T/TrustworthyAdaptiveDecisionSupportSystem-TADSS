namespace TADSS.Policy.Sets;

/// <summary>Nội dung thô của một bộ chính sách đọc từ thư mục: manifest và các file khác theo tên.</summary>
/// <param name="ManifestBytes">Nội dung <c>manifest.json</c>.</param>
/// <param name="Files">Nội dung các file còn lại, khóa là tên file như trong manifest.</param>
public sealed record PolicySource(byte[] ManifestBytes, IReadOnlyDictionary<string, byte[]> Files);
