using Microsoft.Extensions.Logging;

namespace TADSS.Infrastructure.Policies;

/// <summary>
/// Gom các sự kiện đổi file thành một lần nạp: mỗi <see cref="Signal"/> đặt lại hẹn giờ <c>delay</c>, hết hẹn giờ thì chạy <c>reload</c> đúng một lần.
/// Không bao giờ chạy hai lần nạp cùng lúc: sự kiện đến khi đang nạp chỉ ghi nhớ MỘT lần nạp tiếp theo (hàng đợi không tăng theo số sự kiện).
/// Mọi lỗi của <c>reload</c> chỉ được log (tiến trình không dừng); hủy do <see cref="Dispose"/> là bình thường. Hẹn giờ lấy từ <see cref="TimeProvider"/> để test điều khiển được.
/// </summary>
internal sealed class PolicyReloadDebouncer : IDisposable
{
    private readonly Func<CancellationToken, Task> _reload;
    private readonly TimeSpan _delay;
    private readonly ILogger _logger;
    private readonly ITimer _timer;
    private readonly CancellationTokenSource _stopping = new();
    private readonly object _gate = new();
    private bool _running;
    private bool _rerun;
    private bool _disposed;

    /// <summary>Khởi tạo bộ gom sự kiện.</summary>
    /// <param name="reload">Việc nạp lại; nhận token bị hủy khi <see cref="Dispose"/>.</param>
    /// <param name="delay">Khoảng lặng cần có sau sự kiện cuối trước khi nạp.</param>
    /// <param name="timeProvider">Nguồn hẹn giờ.</param>
    /// <param name="logger">Logger.</param>
    public PolicyReloadDebouncer(Func<CancellationToken, Task> reload, TimeSpan delay, TimeProvider timeProvider, ILogger logger)
    {
        _reload = reload ?? throw new ArgumentNullException(nameof(reload));
        _delay = delay;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timer = timeProvider.CreateTimer(_ => OnTimer(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Báo có thay đổi: (đặt lại) hẹn giờ nạp; đang nạp thì nạp thêm một lần sau khi xong.</summary>
    public void Signal()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (_running)
            {
                _rerun = true;
                return;
            }

            _timer.Change(_delay, Timeout.InfiniteTimeSpan);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _timer.Dispose();
        _stopping.Cancel();
    }

    private void OnTimer()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            if (_running)
            {
                _rerun = true;
                return;
            }

            _running = true;
        }

        _ = RunAsync();
    }

    private async Task RunAsync()
    {
        try
        {
            await _reload(_stopping.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Đang tắt ứng dụng (hoặc bộ gom bị hủy)
        }
        catch (Exception ex)
        {
            // Lưới an toàn cuối: lỗi nạp không được làm dừng tiến trình hay hẹn giờ
            _logger.LogWarning("Nạp lại bộ chính sách gặp lỗi ngoài dự kiến ({ExceptionType}); giữ bộ đang dùng.", ex.GetType().Name);
        }
        finally
        {
            lock (_gate)
            {
                _running = false;
                if (_rerun && !_disposed)
                {
                    _rerun = false;
                    _timer.Change(_delay, Timeout.InfiniteTimeSpan);
                }
            }
        }
    }
}
