using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using TADSS.Application.Decisions;
using TADSS.Application.Strategies;
using TADSS.Policy.Conditions;
using TADSS.Policy.Facts;
using TADSS.Policy.Routing;

namespace TADSS.Application.Routing;

/// <summary>
/// Bảng định tuyến đã biên dịch từ <see cref="RoutingDocument"/> (K8), bất biến, chỉ đọc nên an toàn đa luồng. Tên strategy đã phân giải sẵn
/// lúc <see cref="Compile"/>; <see cref="Route"/> thuần (không I/O, không đồng hồ): dựng trường của request một lần, xét theo thứ tự
/// (1) thí nghiệm, nếu đơn thuộc một nhánh đang bật; (2) luật đầu tiên khớp; (3) strategy mặc định.
/// </summary>
public sealed class PolicyRoutingTable
{
    private readonly IReadOnlyDictionary<string, FieldType> _metadataKeys;
    private readonly CompiledExperiment? _experiment;
    private readonly CompiledRule[] _rules;
    private readonly SnapshotRoute _defaultRoute;

    private PolicyRoutingTable(
        IReadOnlyDictionary<string, FieldType> metadataKeys,
        CompiledExperiment? experiment,
        CompiledRule[] rules,
        SnapshotRoute defaultRoute)
    {
        _metadataKeys = metadataKeys;
        _experiment = experiment;
        _rules = rules;
        _defaultRoute = defaultRoute;
    }

    /// <summary>
    /// Biên dịch <paramref name="document"/> (đã qua bộ đọc) thành bảng. Tên strategy phân giải bằng <paramref name="strategies"/>
    /// theo bộ so sánh của từ điển do người gọi cấp. Khóa metadata được sao chép (chỉ để duyệt); <see cref="PolicyFacts"/> luôn dựng trường
    /// theo thứ tự ký tự (phân biệt hoa thường) nên bộ so sánh của <paramref name="metadataKeys"/> do người gọi cấp không ảnh hưởng việc
    /// khớp; bí mật cũng được sao chép.
    /// Giả định <c>PolicySetLinkValidator</c> đã loại đoạn ô chồng nhau nên <see cref="ExperimentArm.RangeEnd"/> không dùng ở đây.
    /// </summary>
    /// <param name="document">Nội dung <c>routing.json</c>.</param>
    /// <param name="strategies">Strategy dùng được theo tên: strategy C# đã đăng ký và các file chính sách của bộ.</param>
    /// <param name="metadataKeys">Khóa metadata được khai báo và kiểu, dùng để dựng trường cho điều kiện <c>metadata.&lt;khóa&gt;</c>.</param>
    /// <param name="experimentSecret">Bí mật của phép băm thí nghiệm; bắt buộc (không rỗng) khi file có <c>experiment</c>.</param>
    /// <exception cref="InvalidOperationException">
    /// Có tên strategy không có trong <paramref name="strategies"/> (thông báo liệt kê từng tên lạ kèm vị trí), hoặc file có thí nghiệm mà
    /// thiếu bí mật. Bộ nạp coi ngoại lệ này là bộ chính sách bị từ chối.
    /// </exception>
    public static PolicyRoutingTable Compile(
        RoutingDocument document,
        IReadOnlyDictionary<string, RegisteredStrategy> strategies,
        IReadOnlyDictionary<string, FieldType> metadataKeys,
        byte[]? experimentSecret)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(strategies);
        ArgumentNullException.ThrowIfNull(metadataKeys);

        var metadataCopy = new Dictionary<string, FieldType>(metadataKeys, StringComparer.Ordinal);
        var unknown = new List<string>();
        var defaultStrategy = Resolve(strategies, document.Default, "default", unknown);
        var rules = new List<CompiledRule>(document.Rules.Count);
        for (var index = 0; index < document.Rules.Count; index++)
        {
            var rule = document.Rules[index];
            var strategy = Resolve(strategies, rule.Strategy, $"rules[{index}]", unknown);
            if (strategy is not null)
            {
                rules.Add(new CompiledRule(rule.When, new SnapshotRoute(strategy, rule.Name, null, null)));
            }
        }

        var experiment = CompileExperiment(document.Experiment, strategies, experimentSecret?.ToArray(), unknown);
        if (unknown.Count > 0 || defaultStrategy is null)
        {
            var available = strategies.Count > 0 ? string.Join(", ", strategies.Keys.Order(StringComparer.Ordinal)) : "không có";
            throw new InvalidOperationException(
                $"routing.json tham chiếu strategy không có trong bộ: {string.Join("; ", unknown)}. Các strategy hợp lệ: [{available}].");
        }

        return new PolicyRoutingTable(metadataCopy, experiment, [.. rules], new SnapshotRoute(defaultStrategy, null, null, null));
    }

    /// <summary>Chọn strategy cho một request theo thứ tự thí nghiệm, luật, mặc định.</summary>
    /// <param name="reservation">Reservation của request.</param>
    /// <param name="context">Ngữ cảnh đánh giá (lịch cao điểm).</param>
    public SnapshotRoute Route(Reservation reservation, DecisionContext context)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        ArgumentNullException.ThrowIfNull(context);

        var facts = PolicyFacts.From(reservation, context, _metadataKeys);
        var armRoute = _experiment?.Route(reservation, facts);
        if (armRoute is not null)
        {
            return armRoute;
        }

        foreach (var rule in _rules)
        {
            if (ConditionEvaluator.Evaluate(rule.When, facts))
            {
                return rule.Route;
            }
        }

        return _defaultRoute;
    }

    private static CompiledExperiment? CompileExperiment(
        Experiment? experiment,
        IReadOnlyDictionary<string, RegisteredStrategy> strategies,
        byte[]? secret,
        List<string> unknown)
    {
        if (experiment is null)
        {
            return null;
        }

        if (secret is not { Length: > 0 })
        {
            throw new InvalidOperationException($"Thí nghiệm '{experiment.Id}' cần bí mật băm (không rỗng) nhưng bí mật chưa được cấu hình.");
        }

        var arms = new List<CompiledArm>(experiment.Arms.Count);
        for (var index = 0; index < experiment.Arms.Count; index++)
        {
            var arm = experiment.Arms[index];
            var strategy = Resolve(strategies, arm.Strategy, $"experiment.arms[{index}]", unknown);
            if (strategy is not null)
            {
                arms.Add(new CompiledArm(arm, new SnapshotRoute(strategy, null, experiment.Id, arm.Name)));
            }
        }

        return new CompiledExperiment(experiment, secret, [.. arms]);
    }

    private static RegisteredStrategy? Resolve(
        IReadOnlyDictionary<string, RegisteredStrategy> strategies,
        string name,
        string location,
        List<string> unknown)
    {
        if (strategies.TryGetValue(name, out var strategy))
        {
            return strategy;
        }

        unknown.Add($"'{name}' ({location})");
        return null;
    }

    /// <summary>Một luật đã phân giải strategy, kết quả dựng sẵn.</summary>
    private sealed record CompiledRule(Condition When, SnapshotRoute Route);

    /// <summary>Một nhánh đã phân giải strategy, kết quả dựng sẵn.</summary>
    private sealed record CompiledArm(ExperimentArm Arm, SnapshotRoute Route);

    /// <summary>Thí nghiệm đã biên dịch: chọn nhánh theo ô băm của đơn vị chia.</summary>
    private sealed class CompiledExperiment(Experiment experiment, byte[] secret, CompiledArm[] arms)
    {
        /// <summary>Kết quả của nhánh chứa ô của đơn; <c>null</c> khi đơn không tham gia hoặc nằm ngoài mọi nhánh đang bật.</summary>
        public SnapshotRoute? Route(Reservation reservation, PolicyFacts facts)
        {
            if (experiment.When is not null && !ConditionEvaluator.Evaluate(experiment.When, facts))
            {
                return null;
            }

            var bucket = ExperimentBucketer.Bucket(secret, experiment.Id, experiment.Salt, UnitKey(reservation));
            foreach (var compiled in arms)
            {
                var arm = compiled.Arm;
                if (bucket >= arm.RangeStart && bucket < arm.RangeStart + arm.Active)
                {
                    return compiled.Route;
                }
            }

            return null;
        }

        /// <summary>Khóa đơn vị chia: mã khách (khách đăng nhập) hoặc mã đơn (khách vãng lai, hoặc khi chia theo đơn), dạng Guid "D".</summary>
        private string UnitKey(Reservation reservation) =>
            experiment.Unit == ExperimentUnit.Customer && reservation.Customer.CustomerId is { } customerId
                ? customerId.ToString("D")
                : reservation.ReservationId.ToString("D");
    }
}
