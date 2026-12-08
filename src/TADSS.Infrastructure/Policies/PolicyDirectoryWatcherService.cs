using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TADSS.Application.Options;
using TADSS.Application.Policies;

namespace TADSS.Infrastructure.Policies;

/// <summary>
/// Worker nền nạp nóng bộ chính sách (Epic 6D, K7): theo dõi thư mục <c>Tadss:Policies:Directory</c> bằng <see cref="FileSystemWatcher"/>; file <c>*.json</c> được tạo,
/// sửa, đổi tên hoặc xóa thì gom sự kiện bằng hẹn giờ <c>ReloadDebounceMs</c> (<see cref="PolicyReloadDebouncer"/>) rồi gọi <see cref="PolicySnapshotLoader.LoadAsync"/>.
/// Công cụ ghi file tạm rồi đổi tên cũng kích hoạt (đổi tên tính theo cả tên cũ lẫn tên mới); nạp lại bộ không đổi chỉ là <c>Unchanged</c> (rẻ).
/// Thư mục bị thay (xóa rồi tạo lại, đổi tên) được phát hiện qua một bộ theo dõi thứ hai ở thư mục cha, bộ theo dõi chính được dựng lại. Mọi lỗi trong sự kiện hay lần nạp chỉ được log
/// (kết quả <c>Rejected</c> giữ bộ cũ, loader đã log và đếm metric): tiến trình không bao giờ dừng vì lỗi ở đây. Chỉ được đăng ký khi <c>Tadss:Policies:Enabled</c> bật.
/// Sau khi dựng bộ theo dõi, worker tự phát một sự kiện để bắt thay đổi xảy ra giữa lần nạp lúc khởi động và lúc bộ theo dõi bắt đầu chạy.
/// </summary>
public sealed class PolicyDirectoryWatcherService : BackgroundService
{
    private readonly Func<CancellationToken, Task<PolicyReloadOutcome>> _load;
    private readonly string _directory;
    private readonly TimeSpan _debounce;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PolicyDirectoryWatcherService> _logger;
    private readonly object _gate = new();
    private PolicyReloadDebouncer? _debouncer;
    private FileSystemWatcher? _directoryWatcher;
    private FileSystemWatcher? _parentWatcher;
    private bool _stopped;

    /// <summary>Khởi tạo worker.</summary>
    /// <param name="loader">Bộ nạp snapshot chính sách.</param>
    /// <param name="options">Cấu hình <c>Tadss:Policies</c> (đã qua validator).</param>
    /// <param name="environment">Môi trường host (thư mục gốc nội dung để phân giải đường dẫn tương đối).</param>
    /// <param name="timeProvider">Đồng hồ của hẹn giờ gom sự kiện.</param>
    /// <param name="logger">Logger.</param>
    public PolicyDirectoryWatcherService(
        PolicySnapshotLoader loader,
        IOptions<PolicyOptions> options,
        IHostEnvironment environment,
        TimeProvider timeProvider,
        ILogger<PolicyDirectoryWatcherService> logger)
        : this(
            (loader ?? throw new ArgumentNullException(nameof(loader))).LoadAsync,
            (options ?? throw new ArgumentNullException(nameof(options))).Value.ReloadDebounceMs,
            PolicyDirectoryResolver.Resolve(options.Value.Directory, (environment ?? throw new ArgumentNullException(nameof(environment))).ContentRootPath),
            timeProvider,
            logger)
    {
    }

    /// <summary>Dùng cho test: thay bộ nạp bằng một hàm.</summary>
    internal PolicyDirectoryWatcherService(
        Func<CancellationToken, Task<PolicyReloadOutcome>> load,
        int debounceMs,
        string directory,
        TimeProvider timeProvider,
        ILogger<PolicyDirectoryWatcherService> logger)
    {
        _load = load ?? throw new ArgumentNullException(nameof(load));
        _debounce = TimeSpan.FromMilliseconds(debounceMs);
        _directory = directory;
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var debouncer = new PolicyReloadDebouncer(ReloadAsync, _debounce, _timeProvider, _logger);
            Volatile.Write(ref _debouncer, debouncer);
            var parentWatcher = CreateParentWatcher();
            var directoryWatcher = CreateDirectoryWatcher();
            lock (_gate)
            {
                _parentWatcher = parentWatcher;
            }

            // Sự kiện của bộ theo dõi cha có thể đã dựng lại bộ theo dõi chính trước dòng này: bộ bị thay phải được giải phóng, không chỉ bị ghi đè
            InstallDirectoryWatcher(directoryWatcher)?.Dispose();

            // Bắt thay đổi giữa lần nạp lúc khởi động và lúc bộ theo dõi bắt đầu chạy; bộ không đổi thì chỉ là Unchanged
            debouncer.Signal();
            _logger.LogInformation("Theo dõi thư mục chính sách {Directory}; gom sự kiện {DebounceMs} ms.", _directory, (int)_debounce.TotalMilliseconds);
            await Task.Delay(Timeout.Infinite, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Ứng dụng đang tắt
        }
        catch (Exception ex)
        {
            // Không để lỗi dựng bộ theo dõi dừng cả tiến trình (BackgroundService mặc định dừng host): bộ đang dùng vẫn chạy, chỉ mất nạp nóng
            _logger.LogError("Không theo dõi được thư mục chính sách ({ExceptionType}); bộ đang dùng vẫn chạy nhưng sẽ không tự nạp lại.", ex.GetType().Name);
        }
        finally
        {
            FileSystemWatcher? directoryWatcher;
            FileSystemWatcher? parentWatcher;
            lock (_gate)
            {
                _stopped = true;
                directoryWatcher = _directoryWatcher;
                parentWatcher = _parentWatcher;
                _directoryWatcher = null;
                _parentWatcher = null;
            }

            // Giải phóng ngoài khóa: Dispose có thể chờ callback đang chạy mà callback cũng cần khóa
            directoryWatcher?.Dispose();
            parentWatcher?.Dispose();
        }
    }

    private async Task ReloadAsync(CancellationToken cancellationToken)
    {
        var outcome = await _load(cancellationToken).ConfigureAwait(false);
        _logger.LogDebug("Nạp lại bộ chính sách sau khi thư mục đổi: {Outcome}.", outcome);
    }

    private FileSystemWatcher? CreateDirectoryWatcher() => TryCreate(
        _directory,
        NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
        OnFileEvent,
        "Chưa theo dõi được thư mục chính sách (thư mục cha sẽ dựng lại khi nó xuất hiện)");

    private FileSystemWatcher? CreateParentWatcher()
    {
        var parent = Path.GetDirectoryName(_directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return parent is not null && Directory.Exists(parent)
            ? TryCreate(parent, NotifyFilters.DirectoryName, OnDirectoryEvent, "Không theo dõi được thư mục cha của thư mục chính sách; thay cả thư mục sẽ không tự nạp lại")
            : null;
    }

    /// <summary>Dựng một bộ theo dõi không đệ quy trên <paramref name="path"/>; mọi sự kiện đi qua <paramref name="onEvent"/> (tên mới, tên cũ) trong một lớp bọc không để lỗi thoát ra luồng của hệ điều hành.</summary>
    private FileSystemWatcher? TryCreate(string path, NotifyFilters filter, Action<string?, string?> onEvent, string failureMessage)
    {
        try
        {
            var watcher = new FileSystemWatcher(path) { Filter = "*", IncludeSubdirectories = false, NotifyFilter = filter };
            watcher.Created += (_, e) => Guarded(onEvent, e.Name, null);
            watcher.Changed += (_, e) => Guarded(onEvent, e.Name, null);
            watcher.Deleted += (_, e) => Guarded(onEvent, e.Name, null);
            watcher.Renamed += (_, e) => Guarded(onEvent, e.Name, e.OldName);
            watcher.Error += (_, e) => OnWatcherError(e.GetException());
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or PlatformNotSupportedException or UnauthorizedAccessException)
        {
            _logger.LogWarning("{Message} ({ExceptionType}): {Path}.", failureMessage, ex.GetType().Name, path);
            return null;
        }
    }

    private void Guarded(Action<string?, string?> handler, string? name, string? oldName)
    {
        try
        {
            handler(name, oldName);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Lỗi khi xử lý sự kiện của thư mục chính sách ({ExceptionType}).", ex.GetType().Name);
        }
    }

    private static bool IsPolicyFile(string? name) => name is not null && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase);

    private void OnFileEvent(string? name, string? oldName)
    {
        if (IsPolicyFile(name) || IsPolicyFile(oldName))
        {
            Signal();
        }
    }

    private void OnDirectoryEvent(string? name, string? oldName)
    {
        var leaf = Path.GetFileName(_directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.Equals(name, leaf, StringComparison.Ordinal) || string.Equals(oldName, leaf, StringComparison.Ordinal))
        {
            RecreateDirectoryWatcher();
            Signal();
        }
    }

    /// <summary>
    /// Xử lý sự kiện <see cref="FileSystemWatcher.Error"/> (tràn bộ đệm sự kiện, thư mục biến mất): dựng lại bộ theo dõi thư mục rồi phát một lần nạp.
    /// <c>internal</c> để test gọi thẳng vì không gây được tràn bộ đệm một cách xác định.
    /// </summary>
    internal void OnWatcherError(Exception? error)
    {
        // Tràn bộ đệm sự kiện hoặc thư mục biến mất: có thể đã lỡ sự kiện nên nạp lại cho chắc và dựng lại bộ theo dõi
        _logger.LogWarning("Bộ theo dõi thư mục chính sách báo lỗi ({ExceptionType}); nạp lại và dựng lại bộ theo dõi.", error?.GetType().Name ?? "Unknown");
        try
        {
            RecreateDirectoryWatcher();
            Signal();
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Không dựng lại được bộ theo dõi thư mục chính sách ({ExceptionType}).", ex.GetType().Name);
        }
    }

    private void RecreateDirectoryWatcher()
    {
        FileSystemWatcher? old;
        lock (_gate)
        {
            if (_stopped)
            {
                return;
            }

            old = _directoryWatcher;
            _directoryWatcher = null;
        }

        old?.Dispose();
        InstallDirectoryWatcher(CreateDirectoryWatcher())?.Dispose();
    }

    /// <summary>
    /// Gắn <paramref name="created"/> làm bộ theo dõi thư mục hiện hành và trả bộ bị thay (hoặc chính <paramref name="created"/> khi worker đã dừng) để người gọi giải phóng
    /// NGOÀI khóa: hai sự kiện (đổi tên thư mục cha, lỗi bộ theo dõi) có thể cùng dựng lại, bộ dựng trước không được rò.
    /// </summary>
    internal FileSystemWatcher? InstallDirectoryWatcher(FileSystemWatcher? created)
    {
        lock (_gate)
        {
            if (_stopped)
            {
                return created;
            }

            var displaced = _directoryWatcher;
            _directoryWatcher = created;
            return displaced;
        }
    }

    private void Signal() => Volatile.Read(ref _debouncer)?.Signal();
}
