using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TADSS.Application.Abstractions.Persistence;
using TADSS.Application.Abstractions.Policies;
using TADSS.Application.Common;
using TADSS.Application.Decisions;
using TADSS.Application.Options;
using TADSS.Application.Routing;
using TADSS.Application.Strategies;
using TADSS.Policy;
using TADSS.Policy.Sets;
using TADSS.Policy.Validation;

namespace TADSS.Application.Policies;

/// <summary>
/// Nạp một bộ chính sách thành <see cref="DecisionSnapshot"/> và hoán đổi vào <see cref="DecisionSnapshotHolder"/> (K7). Singleton; một lần nạp tại một thời điểm
/// (khởi động và watcher không chồng lên nhau). Mọi kết quả khác <see cref="PolicyReloadOutcome.Activated"/> đều giữ nguyên snapshot hiện hành và không ném
/// (chỉ hủy của chính caller được lan ra).
/// <para>
/// Các bước: (1) đọc nguồn qua <see cref="IPolicySourceReader"/>; (2) dựng <see cref="PolicySet"/> bằng <see cref="PolicySetBuilder"/> (sai thì log Warning liệt kê đủ
/// đường dẫn và thông điệp từng lỗi); (3) cùng mã băm nội dung với snapshot hiện hành thì <c>Unchanged</c>; (4) <b>ghi bộ vào kho trước</b> để mọi quyết định về sau
/// trỏ được về đúng nội dung; (5) dựng strategy của từng file cùng hai strategy C# (để định tuyến quay về C# chỉ cần sửa <c>routing.json</c>), biên dịch bảng định tuyến,
/// dựng snapshot rồi hoán đổi.
/// </para>
/// <para>
/// Dựng snapshot (bước 5) diễn ra SAU khi ghi kho (bước 4): một bộ qua được bộ kiểm nhưng không dựng được snapshot (ví dụ hai tên chính sách chỉ khác hoa thường,
/// builder so tên phân biệt hoa thường còn snapshot thì không) bị <c>Rejected</c> khi bộ đã nằm trong <c>policy_sets</c>. Dòng "mồ côi" này là chủ ý: bảng chỉ ghi thêm,
/// không có quyết định nào trỏ tới nó, và lần nạp lại cùng nội dung không ghi trùng (idempotent theo mã băm).
/// </para>
/// <para>
/// Kho chính sách là scoped (DbContext) nên loader singleton không giữ nó: mỗi lần ghi mở một scope qua <see cref="IServiceScopeFactory"/>.
/// </para>
/// </summary>
public sealed class PolicySnapshotLoader
{
    private readonly IPolicySourceReader _reader;
    private readonly IStrategyRegistry _registry;
    private readonly DecisionSnapshotHolder _holder;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly byte[]? _experimentSecret;
    private readonly TadssMetrics _metrics;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<PolicySnapshotLoader> _logger;
    private readonly SemaphoreSlim _loadLock = new(1, 1);

    /// <summary>Khởi tạo bộ nạp.</summary>
    /// <param name="reader">Nguồn nội dung thô của bộ chính sách.</param>
    /// <param name="registry">Strategy C# đã đăng ký (giữ lại trong snapshot và dùng làm tên ngoài cho bộ kiểm).</param>
    /// <param name="holder">Nơi giữ snapshot hiện hành.</param>
    /// <param name="scopeFactory">Tạo scope DI cho kho chính sách (scoped).</param>
    /// <param name="options">Cấu hình <c>Tadss:Policies</c> (đã qua validator).</param>
    /// <param name="metrics">Metric của runtime.</param>
    /// <param name="timeProvider">Đồng hồ (mốc tạo bản ghi kho).</param>
    /// <param name="logger">Logger.</param>
    public PolicySnapshotLoader(
        IPolicySourceReader reader,
        IStrategyRegistry registry,
        DecisionSnapshotHolder holder,
        IServiceScopeFactory scopeFactory,
        IOptions<PolicyOptions> options,
        TadssMetrics metrics,
        TimeProvider timeProvider,
        ILogger<PolicySnapshotLoader> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _holder = holder ?? throw new ArgumentNullException(nameof(holder));
        _scopeFactory = scopeFactory ?? throw new ArgumentNullException(nameof(scopeFactory));
        _metrics = metrics ?? throw new ArgumentNullException(nameof(metrics));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _experimentSecret = PolicyOptionsValidator.TryDecodeExperimentSecret(options.Value.ExperimentSecret, out var secret) ? secret : null;
    }

    /// <summary>Đọc, kiểm và (nếu hợp lệ, khác bộ đang dùng) kích hoạt bộ chính sách hiện có trong nguồn.</summary>
    /// <param name="cancellationToken">Token hủy của caller.</param>
    /// <exception cref="OperationCanceledException">Chỉ khi <paramref name="cancellationToken"/> bị hủy.</exception>
    public async Task<PolicyReloadOutcome> LoadAsync(CancellationToken cancellationToken)
    {
        await _loadLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var outcome = await LoadCoreAsync(cancellationToken).ConfigureAwait(false);
            _metrics.RecordPolicyReload(MetricValue(outcome));
            return outcome;
        }
        finally
        {
            _loadLock.Release();
        }
    }

    private async Task<PolicyReloadOutcome> LoadCoreAsync(CancellationToken cancellationToken)
    {
        // Bước 1 + 2: đọc và dựng bộ; mọi lỗi (thiếu file, sai nội dung, băm lệch) đều giữ snapshot cũ
        PolicySet set;
        try
        {
            var source = await _reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            var externalNames = _registry.All.Select(registered => registered.Strategy.StrategyName).ToHashSet(StringComparer.Ordinal);
            set = PolicySetBuilder.Build(source, externalNames, _experimentSecret is not null);
        }
        catch (PolicyValidationException ex)
        {
            _logger.LogWarning(
                "Bộ chính sách bị từ chối ({ErrorCount} lỗi), giữ bộ đang dùng: {Errors}",
                ex.Errors.Count,
                string.Join("; ", ex.Errors.Select(error => $"{error.Path}: {error.Message}")));
            return PolicyReloadOutcome.Rejected;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                "Không đọc được bộ chính sách ({ExceptionType}: {Message}), giữ bộ đang dùng.",
                ex.GetType().Name,
                ex.Message);
            return PolicyReloadOutcome.Rejected;
        }

        // Bước 3: cùng nội dung thì không ghi, không hoán đổi
        if (string.Equals(set.ContentSha256, _holder.Current.PolicySetContentSha256, StringComparison.Ordinal))
        {
            _logger.LogDebug("Bộ chính sách {SetVersion} không đổi (cùng mã băm nội dung).", set.SetVersion);
            return PolicyReloadOutcome.Unchanged;
        }

        // Bước 4: ghi trước khi hoán đổi để snapshot không bao giờ trỏ tới bộ chưa có trong kho
        Guid id;
        try
        {
            id = await PersistAsync(set, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Chỉ ghi tên kiểu: message của exception hạ tầng có thể chứa chi tiết kết nối
            _logger.LogWarning(
                "Không lưu được bộ chính sách {SetVersion} vào kho ({ExceptionType}), giữ bộ đang dùng.",
                set.SetVersion,
                ex.GetType().Name);
            return PolicyReloadOutcome.PersistenceFailed;
        }

        // Bước 5: dựng snapshot rồi hoán đổi
        DecisionSnapshot next;
        try
        {
            next = BuildSnapshot(set, id);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            _logger.LogWarning("Bộ chính sách {SetVersion} không dựng được snapshot, giữ bộ đang dùng: {Message}", set.SetVersion, ex.Message);
            return PolicyReloadOutcome.Rejected;
        }

        // Cảnh báo, không từ chối: định tuyến có thể đưa đơn khác tiền tệ vào chính sách (cọc 100 % POLICY_NOT_APPLICABLE)
        foreach (var warning in RoutingCurrencyCheck.Find(set))
        {
            _logger.LogWarning("Bộ chính sách {SetVersion}: {Warning}", set.SetVersion, warning);
        }

        _holder.Swap(next);
        _metrics.ReplaceActivePolicySet(set.SetVersion);
        _logger.LogInformation(
            "Đã kích hoạt bộ chính sách {SetVersion} (policy_set_id {PolicySetId}, {PolicyCount} chính sách, routing {RoutingVersion}).",
            set.SetVersion,
            id,
            set.Policies.Count,
            set.RoutingSha256);
        return PolicyReloadOutcome.Activated;
    }

    private async Task<Guid> PersistAsync(PolicySet set, CancellationToken cancellationToken)
    {
        var record = new PolicySetRecord(
            set.SetVersion,
            set.ContentSha256,
            set.ContentJson,
            AuditTimestamps.TruncateToMicroseconds(_timeProvider.GetUtcNow()));
        var scope = _scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var store = scope.ServiceProvider.GetRequiredService<IPolicySetStore>();
            return await store.EnsurePersistedAsync(record, cancellationToken).ConfigureAwait(false);
        }
    }

    private DecisionSnapshot BuildSnapshot(PolicySet set, Guid id)
    {
        // Strategy C# giữ nguyên (cùng instance, cùng breaker và cache) để routing.json có thể trỏ về chúng; strategy của file chính sách dựng mới
        var strategies = new Dictionary<string, RegisteredStrategy>(StringComparer.OrdinalIgnoreCase);
        foreach (var registered in _registry.All)
        {
            strategies[registered.Strategy.StrategyName] = registered;
        }

        for (var index = 0; index < set.Policies.Count; index++)
        {
            var document = set.Policies[index];
            var strategy = new PolicyDecisionStrategy(document, set.Manifest.MetadataKeys);

            // Builder so tên phân biệt hoa thường còn snapshot tra không phân biệt: tên chỉ khác hoa thường với strategy khác thì không thể cùng tồn tại
            if (!strategies.TryAdd(document.Name, new RegisteredStrategy(strategy, Fingerprint(set.Manifest.Policies[index]))))
            {
                throw new InvalidOperationException(
                    $"Tên chính sách '{document.Name}' trùng (không phân biệt hoa thường) với một strategy khác của snapshot.");
            }
        }

        var routing = PolicyRoutingTable.Compile(set.Routing, strategies, set.Manifest.MetadataKeys, _experimentSecret);
        return new DecisionSnapshot(
            strategies,
            routing.Route,
            policySetId: id,
            policySetVersion: set.SetVersion,
            policySetContentSha256: set.ContentSha256,
            routingVersion: set.RoutingSha256);
    }

    // Dấu vân tay tham số = 16 ký tự đầu của SHA-256 file (nội dung file chính là toàn bộ tham số của strategy)
    private static string Fingerprint(ManifestEntry entry) => entry.Sha256[..16];

    private static string MetricValue(PolicyReloadOutcome outcome) => outcome switch
    {
        PolicyReloadOutcome.Activated => TadssMetricNames.PolicyReloadOutcomeActivated,
        PolicyReloadOutcome.Unchanged => TadssMetricNames.PolicyReloadOutcomeUnchanged,
        PolicyReloadOutcome.Rejected => TadssMetricNames.PolicyReloadOutcomeRejected,
        PolicyReloadOutcome.PersistenceFailed => TadssMetricNames.PolicyReloadOutcomePersistenceFailed,
        _ => throw new UnreachableException(),
    };
}
