using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TADSS.Application.Abstractions.Configuration;
using TADSS.Application.Options;
using TADSS.Application.Strategies;
using TADSS.Runtime.Api.Composition;
using TADSS.Strategies.RiskAdjusted;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.UnitTests.Api.Composition;

/// <summary>
/// UT-20 / G-A (plan 6D-C Mục 3.3, 4.1): test cấu hình trên đúng <c>appsettings.json</c> và biến môi trường của service <c>tadss</c> trong compose
/// deploy (<c>SmashCourt-BE/deploy/docker-compose.yml</c>, đọc khi repo BE nằm cạnh repo này): bộ đếm định tuyến <c>HasAdverseHistory</c> có hiệu lực
/// trùng <c>LossCounters</c> của bảng đang dùng, MockAlternative không là đích (luật, strategy mặc định, shadow). Ca lệch: thông báo nêu khóa và bảng,
/// <see cref="RiskRoutingConsistency.EnsureConsistent"/> ném (lúc khởi động ứng dụng không chạy).
/// </summary>
public class RiskRoutingConsistencyTests
{
    private const string MockAlternative = "MockAlternativeDecisionStrategy";

    // Luật giai đoạn PRIMARY (DEVELOPER_GUIDE, plan 6D-C Mục 3.4): khách có thiệt hại đi RiskAdjusted
    private static readonly (string Key, string Value)[] PrimaryRule =
    [
        ("Tadss:Routing:Rules:0:Name", "adverse-history"),
        ("Tadss:Routing:Rules:0:Strategy", RiskRoutingConsistency.RiskAdjustedStrategyName),
        ("Tadss:Routing:Rules:0:When:HasAdverseHistory", "true")
    ];

    private static IConfiguration Appsettings(IEnumerable<(string Key, string Value)> overrides) =>
        new ConfigurationBuilder()
            .AddJsonFile(RepositoryPaths.Resolve("src", "TADSS.Runtime.Api", "appsettings.json"), optional: false)
            .AddInMemoryCollection(overrides.GroupBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase).Select(group => new KeyValuePair<string, string?>(group.Key, group.Last().Value)))
            .Build();

    // appsettings.json, và thêm appsettings.json + compose deploy khi workspace có repo BE (CI của TADSS chỉ có repo này)
    private static IEnumerable<(string Source, IConfiguration Configuration)> FinalConfigurations(params (string Key, string Value)[] extra)
    {
        yield return ("appsettings.json", Appsettings(extra));
        if (DeployComposeEnvironment.TryRead() is { } compose)
        {
            // Bộ tách không được lặng lẽ trả rỗng (đổi tên service, thụt lề): compose deploy luôn đặt Tadss__Shadow__* / Tadss__Strategies__*
            compose.Should().NotBeEmpty("compose deploy phải có biến Tadss__* của service tadss");
            yield return ("appsettings.json + compose deploy", Appsettings(compose.Concat(extra)));
        }
    }

    private static StrategyRoutingOptions Routing(IConfiguration configuration) =>
        configuration.GetSection(StrategyRoutingOptions.SectionName).Get<StrategyRoutingOptions>() ?? new StrategyRoutingOptions();

    private static RiskTable Table(IConfiguration configuration) =>
        ((RiskAdjustedDecisionStrategy)StrategyRegistrations.CreateRiskAdjusted(configuration, DomainTestData.StandardCalendar()).Strategy).Table;

    /// <summary>Cấu hình cuối (hiện tại và khi thêm luật PRIMARY): bộ đếm có hiệu lực trùng <c>LossCounters</c> của bảng, không lệch.</summary>
    [Fact]
    [Trait("CatalogId", "UT-20")]
    public void FindMismatch_AppsettingsAndDeployCompose_CountersMatchLossCounters()
    {
        foreach (var (source, configuration) in FinalConfigurations().Concat(FinalConfigurations(PrimaryRule)))
        {
            var routing = Routing(configuration);
            var table = Table(configuration);

            RiskRoutingConsistency.EffectiveAdverseCounters(routing).Should().Equal(table.LossCounters, source);
            RiskRoutingConsistency.FindMismatch(routing, table).Should().BeNull(source);
        }
    }

    /// <summary>Cấu hình cuối: MockAlternative (bỏ qua lịch sử khách) không là strategy mặc định hay đích của luật nào; chỉ được chạy shadow để so sánh.</summary>
    [Fact]
    [Trait("CatalogId", "UT-20")]
    public void FinalConfiguration_AppsettingsAndDeployCompose_NoRoutingTargetIsMockAlternative()
    {
        foreach (var (source, configuration) in FinalConfigurations())
        {
            var routing = Routing(configuration);
            var targets = routing.Rules.Select(rule => rule.Strategy).Append(routing.DefaultStrategy);

            targets.Should().NotContain(target => string.Equals(target, MockAlternative, StringComparison.OrdinalIgnoreCase), source);
        }
    }

    /// <summary>
    /// Compose deploy chạy cả ba strategy trên mỗi request (P6-95): Default và RiskAdjusted qua định tuyến hoặc shadow, MockAlternative chỉ ở shadow.
    /// Mỗi request có đúng một strategy chính, hai strategy còn lại chạy shadow (trừ khi trùng strategy chính).
    /// </summary>
    [Fact]
    [Trait("CatalogId", "UT-20")]
    public void DeployCompose_AllThreeStrategiesRunOnEveryRequest()
    {
        if (DeployComposeEnvironment.TryRead() is not { } compose)
        {
            return;
        }

        var configuration = Appsettings(compose);
        var shadow = configuration.GetSection(ShadowOptions.SectionName).Get<ShadowOptions>() ?? new ShadowOptions();
        var routing = Routing(configuration);
        var all = new[] { "DefaultDecisionStrategy", RiskRoutingConsistency.RiskAdjustedStrategyName, MockAlternative };

        shadow.Enabled.Should().BeTrue();
        shadow.SampleRate.Should().Be(1.0, "mọi request phải có đủ cả ba strategy để so sánh");
        shadow.AllStrategies().Should().Contain(MockAlternative);
        foreach (var primary in routing.Rules.Select(rule => rule.Strategy).Append(routing.DefaultStrategy).Distinct())
        {
            shadow.AllStrategies().Append(primary).Should().Contain(all, $"strategy chính {primary} cộng các shadow phải đủ ba strategy");
        }
    }

    /// <summary>Bộ tách compose: chỉ khối environment của service <c>tadss</c>, chỉ ba nhóm khóa, bỏ chú thích / dấu nháy, không nạp giá trị <c>${...}</c>.</summary>
    [Fact]
    [Trait("CatalogId", "UT-20")]
    public void DeployComposeEnvironment_Parse_ReadsOnlyRoutingShadowAndStrategyKeysOfTadss()
    {
        string[] compose =
        [
            "services:",
            "  be:",
            "    environment:",
            "      Tadss__Shadow__Strategy: MockAlternativeDecisionStrategy",
            "  tadss:",
            "    image: tadss",
            "    environment:",
            "      ASPNETCORE_ENVIRONMENT: Production",
            "      # Tadss__Routing__DefaultStrategy: MockAlternativeDecisionStrategy",
            "      Tadss__Shadow__Enabled: \"true\"   # bật shadow",
            "      Tadss__Routing__AdverseHistoryCounters__0: Cancelled",
            "      Tadss__Security__ApiKeys__0__KeySha256: ${TADSS_API_KEY_SHA256:?}",
            "      Tadss__Strategies__RiskAdjusted__ActiveTable: ${TABLE:-smashcourt-v1}",
            "  ai:",
            "    environment:",
            "      Tadss__Routing__DefaultStrategy: MockAlternativeDecisionStrategy",
            "volumes:",
            "  tadss:",
            "      Tadss__Routing__DefaultStrategy: MockAlternativeDecisionStrategy"
        ];

        DeployComposeEnvironment.Parse(compose).Should().Equal(
            ("Tadss:Shadow:Enabled", "true"),
            ("Tadss:Routing:AdverseHistoryCounters:0", "Cancelled"));
    }

    /// <summary>
    /// Luật tới RiskAdjusted với bộ đếm lệch bảng (bảng SmashCourt + <c>Cancelled</c>, bảng khách sạn + mặc định): có thông báo nêu khóa, bảng và
    /// hai tập; bộ đếm khớp bảng thì không (bảng khách sạn + <c>Cancelled</c>, như PT).
    /// </summary>
    [Theory]
    [Trait("CatalogId", "UT-20")]
    [InlineData("smashcourt-v1", "Cancelled", false)]
    [InlineData("smashcourt-v1", "NoShow", false)]
    [InlineData("smashcourt-v1", "NoShow,LateCancelled,PaymentExpired", false)]
    [InlineData("smashcourt-v1", "lateCANCELLED,noshow", true)]
    [InlineData("hotel-v1", "", false)]
    [InlineData("hotel-v1", "Cancelled", true)]
    public void FindMismatch_RuleToRiskAdjusted_Theory(string activeTable, string counters, bool consistent)
    {
        var overrides = PrimaryRule.Append(("Tadss:Strategies:RiskAdjusted:ActiveTable", activeTable))
            .Concat(counters.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select((counter, index) => ($"Tadss:Routing:AdverseHistoryCounters:{index}", counter)));
        var configuration = Appsettings(overrides);

        var mismatch = RiskRoutingConsistency.FindMismatch(Routing(configuration), Table(configuration));

        if (consistent)
        {
            mismatch.Should().BeNull();
        }
        else
        {
            mismatch.Should().NotBeNull()
                .And.Contain("Tadss:Routing:AdverseHistoryCounters")
                .And.Contain($"'{activeTable}'")
                .And.Contain(RiskRoutingConsistency.RiskAdjustedStrategyName);
        }
    }

    /// <summary>Không luật nào tới RiskAdjusted (chỉ shadow, hay luật theo giờ tới Default): bộ đếm lệch không ảnh hưởng quyết định nên không chặn.</summary>
    [Fact]
    [Trait("CatalogId", "UT-20")]
    public void FindMismatch_NoRuleToRiskAdjusted_ReturnsNull()
    {
        var configuration = Appsettings(
        [
            ("Tadss:Routing:AdverseHistoryCounters:0", "Cancelled"),
            ("Tadss:Routing:Rules:0:Name", "peak"),
            ("Tadss:Routing:Rules:0:Strategy", "DefaultDecisionStrategy"),
            ("Tadss:Routing:Rules:0:When:PeakHour", "true"),
            ("Tadss:Shadow:Enabled", "true"),
            ("Tadss:Shadow:Strategy", RiskRoutingConsistency.RiskAdjustedStrategyName)
        ]);

        RiskRoutingConsistency.FindMismatch(Routing(configuration), Table(configuration)).Should().BeNull();
    }

    /// <summary>Đường khởi động thật (registry + nguồn luật của DI): lệch thì ném, nêu khóa; khớp thì không ném.</summary>
    [Theory]
    [Trait("CatalogId", "UT-20")]
    [InlineData("Cancelled", false)]
    [InlineData("LateCancelled", true)]
    public void EnsureConsistent_RuntimeCore_Theory(string extraCounter, bool consistent)
    {
        var overrides = PrimaryRule
            .Append(("Tadss:Routing:AdverseHistoryCounters:0", "NoShow"))
            .Append(("Tadss:Routing:AdverseHistoryCounters:1", extraCounter))
            .Append((TestConnectionStrings.Key, TestConnectionStrings.Value));
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRuntimeCore(Appsettings(overrides));
        using var provider = services.BuildServiceProvider();

        var act = () => RiskRoutingConsistency.EnsureConsistent(
            provider.GetRequiredService<IRoutingRulesSource>().Read(new List<string>()), provider.GetRequiredService<IStrategyRegistry>());

        if (consistent)
        {
            act.Should().NotThrow();
        }
        else
        {
            act.Should().Throw<InvalidOperationException>().WithMessage("*Tadss:Routing:AdverseHistoryCounters*smashcourt-v1*");
        }
    }

    /// <summary>Host thật (<c>Program.cs</c> + <c>StartupTasks</c>): luật tới RiskAdjusted với bộ đếm lệch bảng thì không khởi động; bộ đếm khớp thì khởi động.</summary>
    [Theory]
    [Trait("CatalogId", "UT-20")]
    [InlineData("Cancelled", false)]
    [InlineData("LateCancelled", true)]
    public async Task Host_RuleToRiskAdjusted_StartsOnlyWhenCountersMatch_Theory(string extraCounter, bool starts)
    {
        using var baseFactory = new DecisionsApiFactory();
        using var factory = baseFactory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, configuration) =>
            configuration.AddInMemoryCollection(PrimaryRule
                .Append(("Tadss:Routing:AdverseHistoryCounters:0", "NoShow"))
                .Append(("Tadss:Routing:AdverseHistoryCounters:1", extraCounter))
                .Select(pair => new KeyValuePair<string, string?>(pair.Item1, pair.Item2)))));

        if (!starts)
        {
            var act = () => factory.CreateClient();
            act.Should().Throw<InvalidOperationException>().WithMessage("*Tadss:Routing:AdverseHistoryCounters*");
            return;
        }

        using var client = factory.CreateClient();
        (await client.GetAsync("/health/live")).IsSuccessStatusCode.Should().BeTrue();
    }
}
