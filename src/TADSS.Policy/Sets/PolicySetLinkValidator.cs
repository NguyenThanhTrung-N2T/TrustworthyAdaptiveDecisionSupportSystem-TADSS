using TADSS.Policy.Routing;
using TADSS.Policy.Validation;

namespace TADSS.Policy.Sets;

/// <summary>
/// Bước 3 của K7: định tuyến chỉ trỏ tới strategy có thật; thí nghiệm có bí mật, mã hợp lệ, nhánh có tên duy nhất,
/// đoạn ô <c>0 ≤ rangeStart &lt; rangeEnd ≤ 10000</c>, <c>0 ≤ active ≤ rangeEnd − rangeStart</c>, các đoạn không chồng nhau.
/// Đường dẫn lỗi tính trong <c>routing.json</c>.
/// </summary>
public static class PolicySetLinkValidator
{
    /// <summary>Độ dài tối đa của mã thí nghiệm và tên nhánh (cột <c>experiment_id</c>, <c>arm</c>).</summary>
    public const int MaxIdentifierLength = 64;

    /// <summary>Trả mọi lỗi liên kết.</summary>
    /// <param name="routing">Định tuyến.</param>
    /// <param name="knownStrategies">Tên file chính sách trong bộ và tên strategy C# đã đăng ký.</param>
    /// <param name="experimentSecretConfigured">Đã cấu hình bí mật chia nhánh.</param>
    public static IReadOnlyList<PolicyValidationError> Validate(RoutingDocument routing, IReadOnlySet<string> knownStrategies, bool experimentSecretConfigured)
    {
        ArgumentNullException.ThrowIfNull(routing);
        ArgumentNullException.ThrowIfNull(knownStrategies);

        var errors = new List<PolicyValidationError>();
        void Unknown(string path, string strategy)
        {
            if (!knownStrategies.Contains(strategy))
            {
                errors.Add(new PolicyValidationError(path, $"Strategy '{strategy}' không có trong bộ chính sách hay strategy C# đã đăng ký."));
            }
        }

        Unknown("$.default", routing.Default);
        var ruleNames = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < routing.Rules.Count; i++)
        {
            Unknown($"$.rules[{i}].strategy", routing.Rules[i].Strategy);
            if (string.IsNullOrWhiteSpace(routing.Rules[i].Name) || !ruleNames.Add(routing.Rules[i].Name))
            {
                errors.Add(new PolicyValidationError($"$.rules[{i}].name", "Tên luật không rỗng và không trùng."));
            }
        }

        if (routing.Experiment is { } experiment)
        {
            ValidateExperiment(experiment, experimentSecretConfigured, errors, Unknown);
        }

        return errors;
    }

    private static void ValidateExperiment(Experiment experiment, bool secretConfigured, List<PolicyValidationError> errors, Action<string, string> unknown)
    {
        if (!secretConfigured)
        {
            errors.Add(new PolicyValidationError("$.experiment", "Có thí nghiệm nhưng chưa cấu hình bí mật chia nhánh (Tadss:Policies:ExperimentSecret)."));
        }

        if (!IsIdentifier(experiment.Id))
        {
            errors.Add(new PolicyValidationError("$.experiment.id", $"Mã thí nghiệm dài 1…{MaxIdentifierLength} ký tự, chỉ chữ thường, số, '-'."));
        }

        if (string.IsNullOrWhiteSpace(experiment.Salt))
        {
            errors.Add(new PolicyValidationError("$.experiment.salt", "Muối không được rỗng."));
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < experiment.Arms.Count; i++)
        {
            var arm = experiment.Arms[i];
            var path = $"$.experiment.arms[{i}]";
            unknown($"{path}.strategy", arm.Strategy);
            if (!IsIdentifier(arm.Name) || !names.Add(arm.Name))
            {
                errors.Add(new PolicyValidationError($"{path}.name", $"Tên nhánh dài 1…{MaxIdentifierLength} ký tự (chữ thường, số, '-'), không trùng."));
            }

            if (arm.RangeStart < 0 || arm.RangeStart >= arm.RangeEnd || arm.RangeEnd > ExperimentBucketer.BucketCount)
            {
                errors.Add(new PolicyValidationError(path, $"Cần 0 ≤ rangeStart < rangeEnd ≤ {ExperimentBucketer.BucketCount}."));
            }
            else if (arm.Active < 0 || arm.Active > arm.RangeEnd - arm.RangeStart)
            {
                errors.Add(new PolicyValidationError($"{path}.active", "Cần 0 ≤ active ≤ rangeEnd − rangeStart."));
            }

            for (var j = 0; j < i; j++)
            {
                var other = experiment.Arms[j];
                if (arm.RangeStart < other.RangeEnd && other.RangeStart < arm.RangeEnd)
                {
                    errors.Add(new PolicyValidationError(path, $"Đoạn ô chồng lên nhánh '{other.Name}'."));
                }
            }
        }
    }

    private static bool IsIdentifier(string value) =>
        value.Length is > 0 and <= MaxIdentifierLength && value.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-') && value[0] != '-';
}
