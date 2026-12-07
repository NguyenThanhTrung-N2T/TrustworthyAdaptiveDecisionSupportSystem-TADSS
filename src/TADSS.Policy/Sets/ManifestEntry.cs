namespace TADSS.Policy.Sets;

/// <summary>Một file trong manifest: đường dẫn tương đối (tên file trong thư mục chính sách) và SHA-256 hex chữ thường.</summary>
/// <param name="Path">Tên file.</param>
/// <param name="Sha256">SHA-256 của nội dung file.</param>
public sealed record ManifestEntry(string Path, string Sha256);
