using FluentAssertions;
using Microsoft.Extensions.Configuration;
using TADSS.Runtime.Api.Composition;
using TADSS.Strategies.RiskAdjusted;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Api.Composition;

/// <summary>
/// UT-19: cấu hình <c>RiskAdjusted</c> đè bằng biến môi trường đúng kiểu compose deploy (<c>Tadss__Strategies__RiskAdjusted__ActiveTable</c>,
/// tham số ánh xạ, một ô của bảng; dấu <c>__</c> thay <c>:</c>) đi qua provider biến môi trường thật lên trên <c>appsettings.json</c>: chọn đúng bảng,
/// đúng tham số, cho cùng fingerprint với cấu hình tương đương viết bằng khóa <c>:</c>. Biến môi trường có tiền tố riêng của từng test nên không
/// ảnh hưởng test chạy song song, và được xóa sau test.
/// </summary>
public class RiskAdjustedEnvironmentOverrideTests
{
    private const string Section = StrategyRegistrations.RiskAdjustedSectionName;

    private static IConfigurationBuilder Appsettings() =>
        new ConfigurationBuilder().AddJsonFile(RepositoryPaths.Resolve("src", "TADSS.Runtime.Api", "appsettings.json"), optional: false);

    // Đặt biến môi trường (khóa kiểu compose), dựng cấu hình appsettings + biến môi trường như host, rồi xóa biến
    private static IConfiguration WithEnvironment(params (string Key, string Value)[] variables)
    {
        var prefix = $"TADSS_UT19_{Guid.NewGuid():N}_";
        try
        {
            foreach (var (key, value) in variables)
            {
                Environment.SetEnvironmentVariable(prefix + key, value);
            }

            // Provider biến môi trường đọc giá trị lúc Build(), nên xóa biến sau đó không làm mất cấu hình đã dựng
            return Appsettings().AddEnvironmentVariables(prefix).Build();
        }
        finally
        {
            foreach (var (key, _) in variables)
            {
                Environment.SetEnvironmentVariable(prefix + key, null);
            }
        }
    }

    private static IConfiguration WithColonKeys(params (string Key, string Value)[] overrides) =>
        Appsettings().AddInMemoryCollection(overrides.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value))).Build();

    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void CreateRiskAdjusted_ComposeStyleEnvironmentVariables_OverrideAppsettings()
    {
        var configuration = WithEnvironment(
            ("Tadss__Strategies__RiskAdjusted__ActiveTable", "hotel-v1"),
            ("Tadss__Strategies__RiskAdjusted__PLo", "0.12"),
            ("Tadss__Strategies__RiskAdjusted__MCustomer", "7"),
            ("Tadss__Strategies__RiskAdjusted__HalfLifeDays", "365"),
            ("Tadss__Strategies__RiskAdjusted__Tables__hotel-v1__Root__K", "3400"));
        var equivalent = WithColonKeys(
            ($"{Section}:ActiveTable", "hotel-v1"),
            ($"{Section}:PLo", "0.12"),
            ($"{Section}:MCustomer", "7"),
            ($"{Section}:HalfLifeDays", "365"),
            ($"{Section}:Tables:hotel-v1:Root:K", "3400"));

        var registered = StrategyRegistrations.CreateRiskAdjusted(configuration, DomainTestData.StandardCalendar());
        var strategy = registered.Strategy.Should().BeOfType<RiskAdjustedDecisionStrategy>().Subject;
        var options = configuration.GetSection(Section).Get<RiskAdjustedStrategyOptions>()
            ?? throw new InvalidOperationException($"Thiếu section {Section}.");

        strategy.Table.Id.Should().Be("hotel-v1");
        strategy.Table.Currency.Should().Be("EUR");
        strategy.Table.RootK.Should().Be(3400);
        options.PLo.Should().Be(0.12m);
        options.MCustomer.Should().Be(7m);
        options.HalfLifeDays.Should().Be(365);
        options.PHi.Should().Be(RiskAdjustedVectorStrategies.AppsettingsOptions.PHi, "khóa không đè giữ giá trị appsettings");
        registered.OptionsFingerprint.Should()
            .Be(StrategyRegistrations.CreateRiskAdjusted(equivalent, DomainTestData.StandardCalendar()).OptionsFingerprint)
            .And.NotBe(StrategyRegistrations.CreateRiskAdjusted(Appsettings().Build(), DomainTestData.StandardCalendar()).OptionsFingerprint);
    }

    /// <summary>Biến môi trường mang khóa lạ hoặc giá trị sai vẫn bị chặn lúc dựng (fail-fast như khi sửa appsettings).</summary>
    [Theory]
    [Trait("CatalogId", "UT-19")]
    [InlineData("Tadss__Strategies__RiskAdjusted__ActiveTable", "hotel-v2")]
    [InlineData("Tadss__Strategies__RiskAdjusted__CacheTtlMinutes", "60")]
    [InlineData("Tadss__Strategies__RiskAdjusted__HalfLifeDays", "0")]
    [InlineData("Tadss__Strategies__RiskAdjusted__Tables__smashcourt-v1__Root__K", "40000")]
    public void CreateRiskAdjusted_InvalidEnvironmentOverride_Throws(string key, string value)
    {
        var act = () => StrategyRegistrations.CreateRiskAdjusted(WithEnvironment((key, value)), DomainTestData.StandardCalendar());

        act.Should().Throw<InvalidOperationException>().WithMessage($"*{Section}*");
    }
}
