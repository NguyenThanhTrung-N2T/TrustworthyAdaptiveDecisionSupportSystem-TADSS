namespace TADSS.Infrastructure.Policies;

/// <summary>
/// Quy tắc duy nhất đổi <c>Tadss:Policies:Directory</c> thành đường dẫn tuyệt đối, dùng chung cho bộ đọc và bộ theo dõi để hai bên luôn nhìn cùng một thư mục.
/// Đường dẫn tương đối tính từ thư mục gốc nội dung của ứng dụng (<c>IHostEnvironment.ContentRootPath</c>): là thư mục dự án khi <c>dotnet run</c> và ở host test,
/// là thư mục chạy (nơi <c>policies/</c> được chép cạnh file chạy) trong image Docker; không phụ thuộc thư mục làm việc của tiến trình.
/// </summary>
internal static class PolicyDirectoryResolver
{
    /// <summary>Đường dẫn tuyệt đối của thư mục chính sách.</summary>
    /// <param name="configured">Giá trị cấu hình (tương đối hoặc tuyệt đối).</param>
    /// <param name="contentRoot">Thư mục gốc nội dung của ứng dụng.</param>
    public static string Resolve(string configured, string contentRoot) =>
        Path.GetFullPath(Path.IsPathRooted(configured) ? configured : Path.Combine(contentRoot, configured));
}
