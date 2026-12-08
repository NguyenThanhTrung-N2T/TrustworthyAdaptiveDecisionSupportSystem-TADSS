using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Options;

namespace TADSS.Application.Options;

/// <summary>
/// Validator fail-fast cho <see cref="PolicyOptions"/>: thư mục không rỗng, độ trễ gom sự kiện trong khoảng cho phép, bí mật chia nhánh (nếu có) là base64
/// giải mã ra ít nhất <see cref="MinSecretBytes"/> byte. Thông báo lỗi không bao giờ chứa giá trị bí mật.
/// </summary>
public sealed class PolicyOptionsValidator : IValidateOptions<PolicyOptions>
{
    /// <summary>Số byte tối thiểu của bí mật sau khi giải mã base64 (độ dài khóa HMAC-SHA256).</summary>
    public const int MinSecretBytes = 32;

    /// <summary>Độ trễ gom sự kiện tối thiểu (mili giây).</summary>
    public const int MinReloadDebounceMs = 100;

    /// <summary>Độ trễ gom sự kiện tối đa (mili giây).</summary>
    public const int MaxReloadDebounceMs = 60_000;

    /// <summary>
    /// Giải mã bí mật chia nhánh. Trả <c>false</c> (và <c>secret</c> là <c>null</c>) khi chưa cấu hình (null, rỗng, khoảng trắng); chuỗi sai base64 cũng trả <c>false</c>
    /// (validator đã chặn trường hợp đó lúc khởi động).
    /// </summary>
    /// <param name="value">Giá trị <see cref="PolicyOptions.ExperimentSecret"/>.</param>
    /// <param name="secret">Bí mật đã giải mã.</param>
    public static bool TryDecodeExperimentSecret(string? value, [NotNullWhen(true)] out byte[]? secret)
    {
        secret = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        try
        {
            secret = Convert.FromBase64String(value);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, PolicyOptions options)
    {
        var failures = new List<string>();
        var section = PolicyOptions.SectionName;

        if (string.IsNullOrWhiteSpace(options.Directory))
        {
            failures.Add($"{section}:{nameof(options.Directory)} không được rỗng.");
        }

        if (options.ReloadDebounceMs < MinReloadDebounceMs || options.ReloadDebounceMs > MaxReloadDebounceMs)
        {
            failures.Add($"{section}:{nameof(options.ReloadDebounceMs)} phải trong khoảng {MinReloadDebounceMs}..{MaxReloadDebounceMs} (hiện là {options.ReloadDebounceMs}).");
        }

        if (!string.IsNullOrWhiteSpace(options.ExperimentSecret))
        {
            if (!TryDecodeExperimentSecret(options.ExperimentSecret, out var secret))
            {
                failures.Add($"{section}:{nameof(options.ExperimentSecret)} phải là chuỗi base64 hợp lệ.");
            }
            else if (secret.Length < MinSecretBytes)
            {
                failures.Add($"{section}:{nameof(options.ExperimentSecret)} phải giải mã ra ít nhất {MinSecretBytes} byte (hiện là {secret.Length}).");
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
