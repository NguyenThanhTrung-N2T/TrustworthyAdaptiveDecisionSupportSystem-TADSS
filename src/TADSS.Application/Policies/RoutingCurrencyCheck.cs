using TADSS.Policy.Conditions;
using TADSS.Policy.Facts;
using TADSS.Policy.Routing;
using TADSS.Policy.Sets;

namespace TADSS.Application.Policies;

/// <summary>
/// Cảnh báo (không từ chối bộ) khi <c>routing.json</c> có thể đưa đơn khác tiền tệ vào file chính sách (Epic 6D, spec 6D-A Task 9 / 10): chính sách chỉ áp dụng cho một
/// <c>currency</c> và đơn tiền tệ khác nhận cọc 100 % mã <c>POLICY_NOT_APPLICABLE</c>, nên định tuyến phải tự tránh bằng luật theo <c>currency</c>.
/// Hai trường hợp xác định: (1) thí nghiệm mà <c>when</c> không nhắc tới <c>currency</c> (thí nghiệm xét TRƯỚC luật nên bỏ qua luật <c>other-currency</c>);
/// (2) <c>default</c> là file chính sách mà không luật nào nhắc tới <c>currency</c>.
/// </summary>
internal static class RoutingCurrencyCheck
{
    /// <summary>Danh sách cảnh báo (tiếng Việt) của một bộ đã qua mọi bước kiểm; rỗng khi không có rủi ro nhận ra được.</summary>
    public static IReadOnlyList<string> Find(PolicySet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var warnings = new List<string>();
        var routing = set.Routing;
        if (routing.Experiment is { } experiment && !ReferencesCurrency(experiment.When))
        {
            warnings.Add(
                $"thí nghiệm '{experiment.Id}' có thể nhận đơn khác tiền tệ vì điều kiện 'when' của nó không nhắc tới '{FieldCatalog.Currency}' " +
                "(thí nghiệm xét trước mọi luật nên bỏ qua luật theo tiền tệ); thêm điều kiện currency vào 'when' của thí nghiệm.");
        }

        var defaultIsPolicy = set.Policies.Any(policy => string.Equals(policy.Name, routing.Default, StringComparison.OrdinalIgnoreCase));
        if (defaultIsPolicy && !routing.Rules.Any(rule => ReferencesCurrency(rule.When)))
        {
            warnings.Add(
                $"'default' là chính sách '{routing.Default}' và không luật nào điều kiện theo '{FieldCatalog.Currency}': đơn khác tiền tệ của chính sách sẽ nhận cọc 100 % " +
                "(POLICY_NOT_APPLICABLE); thêm luật định tuyến đơn khác tiền tệ về strategy C#.");
        }

        return warnings;
    }

    /// <summary>Đúng khi cây điều kiện (kể cả vế <c>ref</c> của phép so hai trường) nhắc tới trường <c>currency</c>; <c>null</c> (mọi đơn) thì sai.</summary>
    internal static bool ReferencesCurrency(Condition? condition) => condition switch
    {
        null => false,
        CompareCondition compare => IsCurrency(compare.Field) || IsCurrency(compare.RefField),
        AllCondition all => all.Items.Any(ReferencesCurrency),
        AnyCondition any => any.Items.Any(ReferencesCurrency),
        NotCondition not => ReferencesCurrency(not.Inner),
        _ => false
    };

    private static bool IsCurrency(string? field) => string.Equals(field, FieldCatalog.Currency, StringComparison.Ordinal);
}
