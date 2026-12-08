using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using TADSS.Application.Abstractions.Policies;
using TADSS.Application.Options;
using TADSS.Policy.Sets;

namespace TADSS.Infrastructure.Policies;

/// <summary>
/// Đọc bộ chính sách từ thư mục (<c>Tadss:Policies:Directory</c>): <c>manifest.json</c> rồi <b>chỉ</b> các file manifest liệt kê (<c>routing.path</c> và
/// <c>policies[].path</c>), mỗi file nguyên văn từng byte (không đổi dấu xuống dòng, không bỏ BOM; mã băm tính trên đúng các byte này). Không kiểm hợp lệ nội dung:
/// manifest không phải JSON thì trả manifest cùng tập file rỗng để <c>PolicySetBuilder</c> báo lỗi manifest đủ đường dẫn.
/// <para>
/// Đường dẫn trong manifest phải là đường dẫn tương đối nằm trong thư mục: tuyệt đối, có ổ đĩa hoặc dấu <c>\</c>, có đoạn <c>..</c> hay phân giải ra ngoài thư mục
/// đều bị từ chối bằng <see cref="InvalidDataException"/> nêu đường dẫn sai (bộ nạp coi là bộ bị từ chối). File không có thì <see cref="FileNotFoundException"/>.
/// File đang bị ghi (khóa chia sẻ) được thử lại vài lần ngắn rồi mới báo <see cref="IOException"/>.
/// </para>
/// Singleton, không giữ trạng thái.
/// </summary>
public sealed class FilePolicySourceReader : IPolicySourceReader
{
    private const int MaxAttempts = 4;
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(50);

    private readonly string _directory;
    private readonly string _directoryPrefix;
    private readonly TimeProvider _timeProvider;

    /// <summary>Khởi tạo bộ đọc.</summary>
    /// <param name="options">Cấu hình <c>Tadss:Policies</c> (đã qua validator).</param>
    /// <param name="environment">Môi trường host (thư mục gốc nội dung để phân giải đường dẫn tương đối).</param>
    /// <param name="timeProvider">Đồng hồ (khoảng nghỉ giữa các lần thử lại).</param>
    public FilePolicySourceReader(IOptions<PolicyOptions> options, IHostEnvironment environment, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _directory = PolicyDirectoryResolver.Resolve(options.Value.Directory, environment.ContentRootPath);
        _directoryPrefix = _directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
    }

    /// <inheritdoc />
    public async Task<PolicySource> ReadAsync(CancellationToken cancellationToken)
    {
        var manifestBytes = await ReadFileAsync(ManifestParser.FileName, cancellationToken).ConfigureAwait(false);
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var path in ListedPaths(manifestBytes))
        {
            files[path] = await ReadFileAsync(path, cancellationToken).ConfigureAwait(false);
        }

        return new PolicySource(manifestBytes, files);
    }

    /// <summary>Các đường dẫn manifest liệt kê (routing rồi policies, không trùng); rỗng khi manifest không đọc được dạng JSON mong đợi.</summary>
    private static IReadOnlyList<string> ListedPaths(byte[] manifestBytes)
    {
        var json = manifestBytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? manifestBytes.AsMemory(3) : manifestBytes.AsMemory();
        try
        {
            using var document = JsonDocument.Parse(json);
            var paths = new List<string>();
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return paths;
            }

            if (document.RootElement.TryGetProperty("routing", out var routing))
            {
                AddPath(paths, routing);
            }

            if (document.RootElement.TryGetProperty("policies", out var policies) && policies.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in policies.EnumerateArray())
                {
                    AddPath(paths, entry);
                }
            }

            return paths.Distinct(StringComparer.Ordinal).ToArray();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static void AddPath(List<string> paths, JsonElement entry)
    {
        if (entry.ValueKind == JsonValueKind.Object
            && entry.TryGetProperty("path", out var path)
            && path.ValueKind == JsonValueKind.String
            && path.GetString() is { } value)
        {
            paths.Add(value);
        }
    }

    private string ResolveInside(string relative)
    {
        var segments = relative.Split('/');
        if (relative.Length == 0
            || Path.IsPathRooted(relative)
            || relative.Contains(':')
            || relative.Contains('\\')
            || segments.Any(segment => segment is "" or "." or ".."))
        {
            throw new InvalidDataException($"Đường dẫn '{relative}' trong manifest.json không hợp lệ: chỉ nhận đường dẫn tương đối nằm trong thư mục chính sách.");
        }

        var full = Path.GetFullPath(Path.Combine(_directory, relative));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return full.StartsWith(_directoryPrefix, comparison)
            ? full
            : throw new InvalidDataException($"Đường dẫn '{relative}' trong manifest.json phân giải ra ngoài thư mục chính sách.");
    }

    private async Task<byte[]> ReadFileAsync(string relative, CancellationToken cancellationToken)
    {
        var full = ResolveInside(relative);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                // Cho phép bên ghi/đổi tên/xóa file cùng lúc (trình soạn thảo, công cụ triển khai): chỉ thất bại khi họ giữ khóa độc quyền
                await using var stream = new FileStream(
                    full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 4096, FileOptions.Asynchronous);
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
                return buffer.ToArray();
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                throw new FileNotFoundException($"Không có file '{relative}' trong thư mục chính sách '{_directory}'.", relative, ex);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt >= MaxAttempts)
                {
                    throw new IOException($"Không đọc được file '{relative}' sau {MaxAttempts} lần thử (đang bị khóa hoặc ghi dở): {ex.Message}", ex);
                }

                await Task.Delay(RetryDelay, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
