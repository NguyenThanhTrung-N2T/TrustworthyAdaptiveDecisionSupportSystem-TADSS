using FluentAssertions;
using TADSS.Application.Options;
using Xunit;

namespace TADSS.UnitTests.Application.Options;

/// <summary>
/// UT-16: <see cref="PolicyOptionsValidator"/> chặn cấu hình bộ chính sách sai lúc khởi động: thư mục không rỗng, độ trễ gom sự kiện 100..60000 ms,
/// bí mật chia nhánh (nếu có) là base64 giải mã ra ít nhất 32 byte; mặc định hợp lệ.
/// </summary>
public class PolicyOptionsValidatorTests
{
    private static readonly PolicyOptionsValidator Validator = new();

    private static string Secret(int bytes) => Convert.ToBase64String(new byte[bytes]);

    /// <summary>Giá trị mặc định: tắt, thư mục <c>policies</c>, không bí mật, debounce 1000 ms; qua validator.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_Defaults_Succeeds()
    {
        var options = new PolicyOptions();

        options.Enabled.Should().BeFalse();
        options.Directory.Should().Be("policies");
        options.ExperimentSecret.Should().BeNull();
        options.ReloadDebounceMs.Should().Be(1000);
        PolicyOptions.SectionName.Should().Be("Tadss:Policies");
        Validator.Validate(null, options).Succeeded.Should().BeTrue();
    }

    /// <summary>Thư mục rỗng hoặc toàn khoảng trắng bị từ chối, thông báo nêu tên khóa.</summary>
    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_BlankDirectory_Fails(string directory)
    {
        var result = Validator.Validate(null, new PolicyOptions { Directory = directory });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Tadss:Policies:Directory");
    }

    /// <summary>Biên của <c>ReloadDebounceMs</c>: 100 và 60000 hợp lệ, 99 và 60001 không.</summary>
    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(PolicyOptionsValidator.MinReloadDebounceMs, true)]
    [InlineData(PolicyOptionsValidator.MaxReloadDebounceMs, true)]
    [InlineData(PolicyOptionsValidator.MinReloadDebounceMs - 1, false)]
    [InlineData(PolicyOptionsValidator.MaxReloadDebounceMs + 1, false)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public void Validate_ReloadDebounceBounds_MatchExpected(int debounceMs, bool expected)
    {
        var result = Validator.Validate(null, new PolicyOptions { ReloadDebounceMs = debounceMs });

        result.Succeeded.Should().Be(expected);
        if (!expected)
        {
            result.FailureMessage.Should().Contain("Tadss:Policies:ReloadDebounceMs");
        }
    }

    /// <summary>Bí mật: 32 byte trở lên hợp lệ; 31 byte, base64 sai hoặc rỗng chữ nhưng không phải base64 thì bị từ chối.</summary>
    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(32, true)]
    [InlineData(64, true)]
    [InlineData(31, false)]
    [InlineData(1, false)]
    public void Validate_SecretLength_MatchesMinimum(int bytes, bool expected)
    {
        var result = Validator.Validate(null, new PolicyOptions { ExperimentSecret = Secret(bytes) });

        result.Succeeded.Should().Be(expected);
        if (!expected)
        {
            result.FailureMessage.Should().Contain("Tadss:Policies:ExperimentSecret");
        }
    }

    /// <summary>Chuỗi không phải base64 bị từ chối và thông báo KHÔNG chứa giá trị bí mật.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_SecretNotBase64_FailsWithoutEchoingValue()
    {
        const string notBase64 = "khong-phai-base64-!!!";

        var result = Validator.Validate(null, new PolicyOptions { ExperimentSecret = notBase64 });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("base64").And.NotContain(notBase64);
    }

    /// <summary>Không đặt bí mật (null, rỗng, khoảng trắng) nghĩa là chưa cấu hình, không phải lỗi.</summary>
    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Validate_SecretAbsent_Succeeds(string? secret)
    {
        Validator.Validate(null, new PolicyOptions { ExperimentSecret = secret }).Succeeded.Should().BeTrue();
    }

    /// <summary>Nhiều lỗi cùng lúc được gom vào một kết quả.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Validate_MultipleProblems_ReportsAll()
    {
        var result = Validator.Validate(null, new PolicyOptions { Directory = "", ReloadDebounceMs = 5, ExperimentSecret = Secret(3) });

        result.Failures.Should().HaveCount(3);
    }

    /// <summary>Cùng quy tắc giải mã được loader dùng: đúng khi hợp lệ, trả <c>false</c> khi chưa cấu hình.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void TryDecodeExperimentSecret_ConfiguredAndAbsent_ReturnsExpected()
    {
        PolicyOptionsValidator.TryDecodeExperimentSecret(Secret(32), out var decoded).Should().BeTrue();
        decoded.Should().HaveCount(32);
        PolicyOptionsValidator.TryDecodeExperimentSecret(null, out var none).Should().BeFalse();
        none.Should().BeNull();
    }
}
