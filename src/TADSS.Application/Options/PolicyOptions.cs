namespace TADSS.Application.Options;

/// <summary>
/// Cấu hình engine chính sách (Epic 6D): bật thì định tuyến và quyết định đọc từ bộ file chính sách trong <see cref="Directory"/>
/// (manifest + định tuyến + các chính sách), nạp lúc khởi động và nạp nóng khi file đổi. Tắt thì runtime chạy hai strategy C# theo <c>Tadss:Routing</c> như cũ.
/// </summary>
public class PolicyOptions
{
    /// <summary>
    /// Tên section cấu hình trong appsettings.json.
    /// </summary>
    public const string SectionName = "Tadss:Policies";

    /// <summary>
    /// Bật engine chính sách. Mặc định tắt. Bật mà bộ chính sách lúc khởi động không hợp lệ thì ứng dụng không khởi động. Không nạp lại nóng.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Thư mục chứa <c>manifest.json</c> và các file chính sách (đường dẫn tương đối tính từ thư mục chạy của ứng dụng, hoặc tuyệt đối). Mặc định <c>policies</c>.
    /// </summary>
    public string Directory { get; set; } = "policies";

    /// <summary>
    /// Bí mật của phép băm chia nhánh thí nghiệm: chuỗi base64 của ít nhất 32 byte. <b>Bí mật</b>: chỉ đặt bằng biến môi trường hoặc file bí mật,
    /// không bao giờ ghi vào file cấu hình trong repo. Bắt buộc khi <c>routing.json</c> có <c>experiment</c>. Mặc định không đặt.
    /// </summary>
    public string? ExperimentSecret { get; set; }

    /// <summary>
    /// Thời gian chờ (mili giây) gom các sự kiện đổi file thành một lần nạp lại, 100..60000. Mặc định 1000.
    /// </summary>
    public int ReloadDebounceMs { get; set; } = 1000;
}
