using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Shared.DecisionContractSDK.Enums;
using TADSS.Runtime.Api.Composition;
using TADSS.Strategies.Default;
using TADSS.Strategies.RiskAdjusted;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Api.Composition;

/// <summary>
/// UT-19: <see cref="StrategyRegistrations.CreateRiskAdjusted"/> — thiếu section thì không khởi động (không có bảng mặc định), bind đúng
/// <c>appsettings.json</c> và biến môi trường kiểu compose deploy (<c>ActiveTable</c>), khóa lạ / giá trị sai ném lỗi nêu tên section,
/// strategy không cache, fingerprint đổi khi đổi tham số ánh xạ / bảng đang dùng / tham số của Default (nền) và không đổi khi chỉ sửa bảng không dùng.
/// </summary>
public class RiskAdjustedStrategyRegistrationTests
{
    private const string Section = StrategyRegistrations.RiskAdjustedSectionName;
    private const string ActiveTablePath = $"{Section}:Tables:{RiskAdjustedTestTable.TableId}";

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value)))
            .Build();

    // Section thử dùng chung + các khóa đè (khóa sau thắng, như biến môi trường đè appsettings.json)
    private static IConfiguration TableConfig(params (string Key, string Value)[] overrides) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(RiskAdjustedTestTable.Settings)
            .AddInMemoryCollection(overrides.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value)))
            .Build();

    private static IConfiguration Appsettings(params (string Key, string Value)[] overrides) =>
        new ConfigurationBuilder()
            .AddJsonFile(RepositoryPaths.Resolve("src", "TADSS.Runtime.Api", "appsettings.json"), optional: false)
            .AddInMemoryCollection(overrides.Select(pair => new KeyValuePair<string, string?>(pair.Key, pair.Value)))
            .Build();

    private static string FingerprintOf(IConfiguration configuration) =>
        StrategyRegistrations.CreateRiskAdjusted(configuration, DomainTestData.StandardCalendar()).OptionsFingerprint;

    /// <summary>Không có section: không dựng được, thông báo nêu tên section (giữ fail-fast, không có bảng mặc định trong mã).</summary>
    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void CreateRiskAdjusted_NoSection_Throws()
    {
        var act = () => StrategyRegistrations.CreateRiskAdjusted(Config(), DomainTestData.StandardCalendar());

        act.Should().Throw<InvalidOperationException>()
            .WithMessage($"*{Section}*")
            .WithInnerException<ArgumentException>();
    }

    /// <summary><c>appsettings.json</c> thật: bảng <c>smashcourt-v1</c> (VND), tên và phiên bản đúng, không cache, tham số ánh xạ bằng mặc định của POCO.</summary>
    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void CreateRiskAdjusted_Appsettings_BindsActiveTableAndDisablesCache()
    {
        var registered = StrategyRegistrations.CreateRiskAdjusted(Appsettings(), DomainTestData.StandardCalendar());

        var strategy = registered.Strategy.Should().BeOfType<RiskAdjustedDecisionStrategy>().Subject;
        strategy.StrategyName.Should().Be("RiskAdjustedDecisionStrategy");
        strategy.StrategyVersion.Should().Be("1.0.0");
        strategy.CachePolicy.IsEnabled.Should().BeFalse();
        strategy.CachePolicy.Ttl.Should().BeNull();
        strategy.Table.Id.Should().Be("smashcourt-v1");
        strategy.Table.Currency.Should().Be("VND");
        registered.OptionsFingerprint.Should().MatchRegex("^[0-9a-f]{16}$");

        var bound = Appsettings().GetSection(Section).Get<RiskAdjustedStrategyOptions>()
            ?? throw new InvalidOperationException($"appsettings.json thiếu section {Section}.");
        var poco = new RiskAdjustedStrategyOptions();
        new[] { bound.PLo, bound.PHi, bound.RLo, bound.RHi, bound.M, bound.MCustomer, bound.HalfLifeDays }
            .Should().Equal(poco.PLo, poco.PHi, poco.RLo, poco.RHi, poco.M, poco.MCustomer, poco.HalfLifeDays);
    }

    /// <summary>Biến môi trường kiểu compose deploy đè <c>ActiveTable</c> chọn đúng bảng khác (đơn EUR của PT dùng <c>hotel-v1</c>).</summary>
    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void CreateRiskAdjusted_ActiveTableOverride_SelectsOtherTable()
    {
        var strategy = (RiskAdjustedDecisionStrategy)StrategyRegistrations
            .CreateRiskAdjusted(Appsettings(($"{Section}:ActiveTable", "hotel-v1")), DomainTestData.StandardCalendar()).Strategy;

        strategy.Table.Id.Should().Be("hotel-v1");
        strategy.Table.Currency.Should().Be("EUR");
        strategy.Table.LossCounters.Should().Equal("Cancelled");
    }

    /// <summary>Khóa lạ (kể cả <c>CacheTtlMinutes</c>, ô đặt trước lạ) hoặc giá trị sai: ném lỗi nêu tên section.</summary>
    [Theory]
    [Trait("CatalogId", "UT-19")]
    [InlineData($"{Section}:CacheTtlMinutes", "60")]
    [InlineData($"{ActiveTablePath}:LeadTimeCells:Days181To365:N", "1")]
    [InlineData($"{ActiveTablePath}:Root:K", "101")]
    [InlineData($"{ActiveTablePath}:LossCounters:2", "PaymentExpired")]
    [InlineData($"{Section}:ActiveTable", "khong-co")]
    [InlineData($"{Section}:PLo", "0.5")]
    [InlineData($"{Section}:RHi", "0.80001")]
    public void CreateRiskAdjusted_InvalidOrUnknownKey_ThrowsNamingSection(string key, string value)
    {
        var act = () => StrategyRegistrations.CreateRiskAdjusted(TableConfig((key, value)), DomainTestData.StandardCalendar());

        act.Should().Throw<InvalidOperationException>().WithMessage($"*{Section}*");
    }

    /// <summary>Section của Default sai thì RiskAdjusted (dựng nền từ section đó) cũng không dựng được.</summary>
    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void CreateRiskAdjusted_InvalidDefaultSection_Throws()
    {
        var act = () => StrategyRegistrations.CreateRiskAdjusted(
            TableConfig(("Tadss:Strategies:Default:NoShowReviewThreshold", "0")), DomainTestData.StandardCalendar());

        act.Should().Throw<InvalidOperationException>().WithMessage("*Tadss:Strategies:Default*");
    }

    /// <summary>Fingerprint đổi khi đổi một tham số ánh xạ, một ô của bảng đang dùng, bảng đang dùng, hoặc tham số của Default (nền).</summary>
    [Theory]
    [Trait("CatalogId", "UT-19")]
    [InlineData($"{Section}:PLo", "0.12")]
    [InlineData($"{Section}:PHi", "0.45")]
    [InlineData($"{Section}:RHi", "0.75")]
    [InlineData($"{Section}:M", "21")]
    [InlineData($"{Section}:MCustomer", "6")]
    [InlineData($"{Section}:HalfLifeDays", "365")]
    [InlineData($"{Section}:RLo", "0.25")]
    [InlineData($"{ActiveTablePath}:Root:K", "26")]
    [InlineData($"{ActiveTablePath}:LeadTimeCells:Days8To30:N", "3")]
    [InlineData($"{ActiveTablePath}:Currency", "EUR")]
    [InlineData("Tadss:Strategies:Default:StandardDepositRate", "0.6")]
    [InlineData("Tadss:Strategies:Default:NoShowReviewThreshold", "3")]
    public void CreateRiskAdjusted_ChangedParameter_ChangesFingerprint(string key, string value)
    {
        FingerprintOf(TableConfig((key, value))).Should().NotBe(FingerprintOf(TableConfig()));
    }

    /// <summary>Đổi bảng đang dùng (<c>ActiveTable</c>) hoặc lịch cao điểm (dùng bởi strategy nền) cũng đổi fingerprint.</summary>
    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void CreateRiskAdjusted_ChangedActiveTableOrCalendar_ChangesFingerprint()
    {
        var baseline = FingerprintOf(Appsettings());
        var weekdayOnly = new Shared.DecisionContractSDK.Domain.BranchCalendar(
            [new Shared.DecisionContractSDK.Domain.PeakWindow(DayOfWeek.Monday, new TimeOnly(17, 0), new TimeOnly(21, 0))]);

        FingerprintOf(Appsettings(($"{Section}:ActiveTable", "hotel-v1"))).Should().NotBe(baseline);
        StrategyRegistrations.CreateRiskAdjusted(Appsettings(), weekdayOnly).OptionsFingerprint.Should().NotBe(baseline);
    }

    /// <summary>
    /// Hai ngưỡng của nền (khác mặc định, khác nhau) đi đúng chỗ vào strategy: dòng "còn X lần không đến" dùng <c>NoShowReviewThreshold</c>,
    /// dòng "còn Y lần giữ chỗ mà không thanh toán" dùng <c>PaymentExpiryRejectThreshold</c> (đổi chỗ hai số nguyên thì test đỏ).
    /// </summary>
    [Fact]
    [Trait("CatalogId", "UT-19")]
    public async Task CreateRiskAdjusted_DefaultThresholds_ReachReasonsInTheRightPlace()
    {
        var configuration = TableConfig(
            ("Tadss:Strategies:Default:NoShowReviewThreshold", "4"),
            ("Tadss:Strategies:Default:PaymentExpiryRejectThreshold", "7"));
        var reservation = DomainTestData.CreateReservation(customer: DomainTestData.CreateMember(
            CustomerTier.STANDARD, DomainTestData.CreateHistory(noShowCount: 1, completedCount: 2, paymentExpiredCount: 1)));

        var decision = await StrategyRegistrations.CreateRiskAdjusted(configuration, DomainTestData.StandardCalendar()).Strategy
            .EvaluateAsync(reservation, DomainTestData.CreateContext(), CancellationToken.None);

        // X = 4 − 1 = 3; Y = max(7, 2 + 1) − 1 = 6 (đổi chỗ thì X = 6 "ngưỡng 7", Y = 3)
        decision.Reasons.Should().Contain("Còn 3 lần không đến nữa thì đơn sau phải chờ quản lý duyệt (ngưỡng 4).");
        decision.Reasons.Should().Contain(
            "Còn 6 lần giữ chỗ mà không thanh toán nữa thì đơn sau bị từ chối (ngưỡng 7 lần và nhiều hơn số lần hoàn tất).");
    }

    /// <summary>Sửa một bảng không dùng, hoặc đổi thứ tự / hoa thường của bộ đếm: fingerprint giữ nguyên (không ảnh hưởng quyết định).</summary>
    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void CreateRiskAdjusted_UnusedTableOrCounterOrder_KeepsFingerprint()
    {
        var baseline = FingerprintOf(Appsettings());

        FingerprintOf(Appsettings(($"{Section}:Tables:hotel-v1:Root:K", "3393"))).Should().Be(baseline);
        FingerprintOf(Appsettings(
            ($"{Section}:Tables:smashcourt-v1:LossCounters:0", "latecancelled"),
            ($"{Section}:Tables:smashcourt-v1:LossCounters:1", "NOSHOW"))).Should().Be(baseline);
    }

    /// <summary>
    /// Strategy nền là bản Default dựng từ section Default: khách sạch nhận đúng quyết định của <see cref="DefaultDecisionStrategy"/>
    /// đã đăng ký (cùng mức cọc, cùng mã lý do).
    /// </summary>
    [Fact]
    [Trait("CatalogId", "UT-19")]
    public async Task CreateRiskAdjusted_CleanCustomer_ReturnsDefaultDecision()
    {
        var configuration = Appsettings();
        var calendar = DomainTestData.StandardCalendar();
        var reservation = DomainTestData.CreateReservation(customer: DomainTestData.CreateMember(CustomerTier.SILVER, DomainTestData.CreateHistory()));

        var risk = await StrategyRegistrations.CreateRiskAdjusted(configuration, calendar).Strategy
            .EvaluateAsync(reservation, DomainTestData.CreateContext(), CancellationToken.None);
        var baseline = await StrategyRegistrations.CreateDefault(configuration, calendar).Strategy
            .EvaluateAsync(reservation, DomainTestData.CreateContext(), CancellationToken.None);

        risk.Status.Should().Be(baseline.Status);
        risk.DepositRate.Should().Be(baseline.DepositRate);
        risk.ReasonCode.Should().Be(baseline.ReasonCode);
        risk.Reasons.Should().Equal(baseline.Reasons);
        risk.RiskAssessment.Should().BeNull();
    }
}
