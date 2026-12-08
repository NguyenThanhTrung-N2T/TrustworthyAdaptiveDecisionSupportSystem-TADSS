using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TADSS.Application.Common;
using TADSS.Application.Decisions;
using TADSS.Application.Options;

namespace TADSS.Application.Shadow;

/// <summary>
/// Hiện thực <see cref="IShadowDispatcher"/> bằng <see cref="Channel"/> có giới hạn (một reader, <c>FullMode = Wait</c> nhưng chỉ dùng
/// <c>TryWrite</c> nên đầy thì bỏ việc, không chặn). Singleton. Khi <c>Enabled = false</c> không tạo hàng đợi và <see cref="Dispatch"/> không làm gì.
/// Bật mà <c>Strategy</c> không có trong snapshot lúc khởi động thì ném <see cref="InvalidOperationException"/> ngay khi dựng (ứng dụng không khởi động).
/// <para>
/// Ngoại lệ: khi engine chính sách bật (<c>Tadss:Policies:Enabled</c>), snapshot lúc dựng có thể còn là snapshot legacy (bộ chính sách nạp sau) nên một strategy
/// shadow chỉ có trong bộ chính sách sẽ bị từ chối nhầm; khi đó việc kiểm dời sang <see cref="EnsureShadowStrategyResolvable"/>, composition root gọi sau khi nạp bộ lúc khởi động.
/// Không gọi thì việc shadow vẫn bị bỏ an toàn ở <c>ShadowExecutor</c> (<c>tadss.shadow.dropped{reason="not_in_snapshot"}</c>).
/// </para>
/// </summary>
public sealed class ShadowDispatcher : IShadowDispatcher
{
    private static readonly ChannelReader<ShadowWorkItem> EmptyReader = CreateEmptyReader();

    private readonly ShadowOptions _options;
    private readonly IDecisionSnapshotProvider _snapshots;
    private readonly TadssMetrics _metrics;
    private readonly ILogger<ShadowDispatcher> _logger;
    private readonly string _shadowStrategyName = "";
    private readonly Channel<ShadowWorkItem>? _channel;

    /// <summary>Khởi tạo dispatcher từ cấu hình <c>Tadss:Shadow</c>.</summary>
    /// <param name="options">Cấu hình shadow.</param>
    /// <param name="policyOptions">Cấu hình engine chính sách (bật thì dời việc kiểm tên strategy shadow sang <see cref="EnsureShadowStrategyResolvable"/>).</param>
    /// <param name="snapshots">Nguồn snapshot (kiểm tên strategy shadow với snapshot lúc khởi động khi bật).</param>
    /// <param name="metrics">Metric của runtime.</param>
    /// <param name="logger">Logger.</param>
    /// <exception cref="InvalidOperationException">Khi bật shadow, engine chính sách tắt và strategy shadow không có trong snapshot lúc khởi động.</exception>
    public ShadowDispatcher(
        IOptions<ShadowOptions> options,
        IOptions<PolicyOptions> policyOptions,
        IDecisionSnapshotProvider snapshots,
        TadssMetrics metrics,
        ILogger<ShadowDispatcher> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(policyOptions);
        _options = options.Value;
        _snapshots = snapshots ?? throw new ArgumentNullException(nameof(snapshots));
        _metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        if (!_options.Enabled)
        {
            return;
        }

        // Tên lưu theo cấu hình: so sánh với strategy chính không phân biệt hoa thường nên không cần tên chuẩn của snapshot
        _shadowStrategyName = _options.Strategy;
        if (!policyOptions.Value.Enabled)
        {
            EnsureShadowStrategyResolvable();
        }

        _channel = Channel.CreateBounded<ShadowWorkItem>(new BoundedChannelOptions(_options.QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
        });
    }

    /// <summary>
    /// Kiểm tên strategy shadow có trong snapshot hiện hành; không có thì ném <see cref="InvalidOperationException"/> nêu tên lạ và danh sách hợp lệ.
    /// Không làm gì khi shadow tắt. Dựng dispatcher tự gọi khi engine chính sách tắt; khi bật, composition root gọi sau khi nạp bộ chính sách lúc khởi động.
    /// </summary>
    /// <exception cref="InvalidOperationException">Strategy shadow không có trong snapshot hiện hành.</exception>
    public void EnsureShadowStrategyResolvable()
    {
        if (!_options.Enabled)
        {
            return;
        }

        var snapshot = _snapshots.Current;
        if (!snapshot.TryResolve(_options.Strategy, out _))
        {
            var known = string.Join(", ", snapshot.Strategies.Values.Select(registered => registered.Strategy.StrategyName).Order(StringComparer.Ordinal));
            throw new InvalidOperationException(
                $"{ShadowOptions.SectionName}:{nameof(ShadowOptions.Strategy)} = '{_options.Strategy}' không có trong registry. Strategy hợp lệ: {known}.");
        }
    }

    /// <summary>Đầu đọc của hàng đợi; khi shadow tắt là hàng đợi rỗng đã đóng.</summary>
    public ChannelReader<ShadowWorkItem> Reader => _channel?.Reader ?? EmptyReader;

    /// <inheritdoc />
    public void Dispatch(string primaryStrategyName, ShadowWorkItem item)
    {
        if (_channel is null)
        {
            return;
        }

        try
        {
            if (string.Equals(primaryStrategyName, _shadowStrategyName, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogDebug("Bỏ qua shadow: strategy chính {StrategyName} trùng strategy shadow.", primaryStrategyName);
                return;
            }

            if (!IsSampled())
            {
                return;
            }

            if (!_channel.Writer.TryWrite(item))
            {
                _metrics.RecordShadowDropped();
                _logger.LogDebug("Hàng đợi shadow đầy: bỏ việc của đơn {ReservationId}.", item.Reservation.ReservationId);
            }
        }
        catch (Exception ex)
        {
            // Shadow không bao giờ được làm hỏng request chính
            _logger.LogWarning("Gửi việc shadow thất bại ({ExceptionType}); bỏ qua.", ex.GetType().Name);
        }
    }

    private bool IsSampled() => _options.SampleRate switch
    {
        >= 1 => true,
        <= 0 => false,
        var rate => Random.Shared.NextDouble() < rate,
    };

    private static ChannelReader<ShadowWorkItem> CreateEmptyReader()
    {
        var channel = Channel.CreateUnbounded<ShadowWorkItem>();
        channel.Writer.Complete();
        return channel.Reader;
    }
}
