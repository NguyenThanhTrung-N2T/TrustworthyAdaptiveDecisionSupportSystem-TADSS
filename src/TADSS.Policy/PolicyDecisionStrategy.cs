using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Interfaces;
using TADSS.Policy.Documents;
using TADSS.Policy.Engine;
using TADSS.Policy.Facts;

namespace TADSS.Policy;

/// <summary>
/// Strategy chạy một file chính sách: <see cref="StrategyName"/> là tên chính sách, <see cref="StrategyVersion"/> là phiên bản của file.
/// Không giữ trạng thái đổi được (an toàn khi dùng chung), tắt cache (K10: đánh giá chỉ vài micro giây, rẻ hơn một vòng Redis).
/// Request khác tiền tệ của chính sách nhận cọc 100 % mã <see cref="PolicyReasonCodes.PolicyNotApplicable"/> thay vì ném lỗi (R6).
/// </summary>
public sealed class PolicyDecisionStrategy : IReservationDecisionStrategy
{
    private readonly PolicyDocument _document;
    private readonly IReadOnlyDictionary<string, FieldType> _metadataKeys;

    /// <summary>Khởi tạo từ một chính sách đã qua bộ kiểm.</summary>
    /// <param name="document">Chính sách.</param>
    /// <param name="metadataKeys">Khóa metadata được khai báo (cùng bộ đã dùng khi đọc file).</param>
    public PolicyDecisionStrategy(PolicyDocument document, IReadOnlyDictionary<string, FieldType> metadataKeys)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(metadataKeys);

        _document = document;
        _metadataKeys = new Dictionary<string, FieldType>(metadataKeys, StringComparer.Ordinal);
    }

    /// <summary>Tên chính sách.</summary>
    public string StrategyName => _document.Name;

    /// <summary>Phiên bản của file chính sách.</summary>
    public string StrategyVersion => _document.Version;

    /// <summary>Luôn tắt cache (K10).</summary>
    public StrategyCachePolicy CachePolicy => StrategyCachePolicy.Disabled;

    /// <summary>Chính sách đang chạy.</summary>
    public PolicyDocument Document => _document;

    /// <inheritdoc />
    public Task<StrategyDecision> EvaluateAsync(Reservation reservation, DecisionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reservation);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        if (!string.Equals(reservation.Currency, _document.Currency, StringComparison.Ordinal))
        {
            return Task.FromResult(StrategyDecision.Approve(
                1m,
                PolicyReasonCodes.PolicyNotApplicable,
                [$"Chính sách {_document.Name} không áp dụng cho tiền tệ {reservation.Currency}; áp dụng cọc 100%."]));
        }

        var facts = PolicyFacts.From(reservation, context, _metadataKeys);
        return Task.FromResult(PolicyEvaluator.Decide(_document, facts));
    }
}
