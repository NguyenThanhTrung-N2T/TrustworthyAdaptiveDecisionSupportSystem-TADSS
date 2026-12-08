using System.Globalization;
using System.Net;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shared.DecisionContractSDK.DTOs.Decisions;
using Shared.DecisionContractSDK.Enums;
using TADSS.IntegrationTests.Infrastructure;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.IntegrationTests.Policy;

/// <summary>
/// IT-16 (Epic 6D, O1a qua API): cùng một loạt request nghiệp vụ gửi qua <c>POST /api/v2/decisions</c> tới hai host thật dùng chung PostgreSQL + Redis và cùng đồng hồ:
/// host bật engine chính sách (<c>Tadss:Policies:Enabled=true</c>, bộ đi kèm image) và host tắt (đường C# như develop), cả hai cấu hình strategy như bản deploy
/// (giảm cọc giờ thấp điểm STANDARD/SILVER 30 %, không cache). Mỗi ca phải cho đúng kết quả nghiệp vụ mong đợi và hai host trả cùng trạng thái, cọc, mã lý do,
/// loại khuyến nghị, hạn duyệt; host chính sách ghi <c>policy_set_id</c>, host C# để trống. Đơn khác VND đi theo luật định tuyến sang strategy C#.
/// </summary>
[Collection(TadssInfrastructureCollection.Name)]
[Trait("Category", "Integration")]
public class PolicyApiParityTests : DecisionApiTestBase
{
    private const string PolicyStrategy = "smashcourt-default";
    private const string CSharpStrategy = "DefaultDecisionStrategy";

    // Thứ Sáu 20/11/2026 giờ chi nhánh: 18:00 là cao điểm, 09:00 là thấp điểm (Tadss:Calendar mặc định)
    private static readonly DateTimeOffset PeakStart = new(2026, 11, 20, 18, 0, 0, TimeSpan.FromHours(7));
    private static readonly DateTimeOffset OffPeakStart = new(2026, 11, 20, 9, 0, 0, TimeSpan.FromHours(7));

    /// <summary>Cấu hình strategy như <c>SmashCourt-BE/deploy/docker-compose.yml</c> (P6-58, P6-59), áp cho cả hai host.</summary>
    private static readonly KeyValuePair<string, string?>[] DeployStrategySettings =
    [
        new("Tadss:Strategies:Default:CacheTtlMinutes", "0"),
        new("Tadss:Strategies:MockAlternative:CacheTtlMinutes", "0"),
        new("Tadss:Strategies:Default:OffPeakDiscountEnabled", "true"),
        new("Tadss:Strategies:Default:OffPeakDiscountRate", "0.3"),
        new("Tadss:Strategies:Default:OffPeakDiscountTiers:0", "STANDARD"),
        new("Tadss:Strategies:Default:OffPeakDiscountTiers:1", "SILVER")
    ];

    private readonly PolicyTempDirectory _policies = PolicyTempDirectory.CopyShipped();

    public PolicyApiParityTests(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    /// <inheritdoc />
    protected override IEnumerable<KeyValuePair<string, string?>> EarlySettings =>
        [.. DeployStrategySettings, new("Tadss:Policies:Enabled", "true"), new("Tadss:Policies:Directory", _policies.Path)];

    /// <inheritdoc />
    public override async Task DisposeAsync()
    {
        await base.DisposeAsync();
        _policies.Dispose();
    }

    /// <summary>Các ca nghiệp vụ: tên, cách đổi request mẫu (GOLD, 228.000 VND, cao điểm), kết quả mong đợi (trạng thái, tỷ lệ cọc hoặc null, mã lý do).</summary>
    public static TheoryData<string, DecisionStatus, string?, string> Cases => new()
    {
        { "gold-peak", DecisionStatus.APPROVED, "0.3", "TIER_DEPOSIT" },
        { "platinum-peak", DecisionStatus.APPROVED, "0.2", "TIER_DEPOSIT" },
        { "silver-peak", DecisionStatus.APPROVED, "0.4", "TIER_DEPOSIT" },
        { "silver-offpeak-clean", DecisionStatus.APPROVED, "0.3", "OFF_PEAK_DEPOSIT" },
        { "standard-offpeak-clean", DecisionStatus.APPROVED, "0.3", "OFF_PEAK_DEPOSIT" },
        { "standard-offpeak-noshow", DecisionStatus.APPROVED, "0.5", "TIER_DEPOSIT" },
        { "guest-offpeak", DecisionStatus.APPROVED, "0.5", "TIER_DEPOSIT" },
        { "high-value", DecisionStatus.NEED_APPROVAL, null, "HIGH_VALUE_REVIEW" },
        { "no-show-history", DecisionStatus.NEED_APPROVAL, null, "NO_SHOW_HISTORY_REVIEW" },
        { "repeated-payment-expiry", DecisionStatus.REJECTED, null, "REPEATED_PAYMENT_EXPIRY" },
        { "eur-routed-to-csharp", DecisionStatus.APPROVED, "0.3", "TIER_DEPOSIT" }
    };

    [Theory]
    [Trait("CatalogId", "IT-16")]
    [MemberData(nameof(Cases))]
    public async Task Decide_SameRequest_PolicyHostMatchesCSharpHost(string name, DecisionStatus status, string? rate, string reasonCode)
    {
        await using var legacy = CreateLegacyHost();
        using var legacyClient = legacy.CreateClient();

        var policy = await PostAsync(name, Api);
        var csharp = await PostAsync(name, legacyClient);

        policy.Status.Should().Be(status, name);
        policy.ReasonCode.Should().Be(reasonCode, name);
        (policy.Deposit?.Rate).Should().Be(rate is null ? null : decimal.Parse(rate, CultureInfo.InvariantCulture), name);
        Comparable(policy).Should().BeEquivalentTo(Comparable(csharp), name);
        policy.Reasons.Should().NotBeEmpty(name);
        csharp.StrategyName.Should().Be(CSharpStrategy);
        policy.StrategyName.Should().Be(name == "eur-routed-to-csharp" ? CSharpStrategy : PolicyStrategy);

        var rows = await ReadExecutionsAsync();
        rows.Single(row => row.DecisionId == policy.DecisionId).PolicySetId.Should().NotBeNull("host chính sách luôn ghi bộ đang phục vụ, kể cả khi định tuyến sang C#");
        rows.Single(row => row.DecisionId == csharp.DecisionId).PolicySetId.Should().BeNull("engine chính sách tắt thì không có bộ chính sách");
    }

    /// <summary>
    /// Các trường của C5 (plan 6D): trạng thái, cọc (tỷ lệ, số tiền, tiền tệ), loại thực thi, fallback, mã lý do, loại khuyến nghị, hạn duyệt.
    /// Không so <c>reasons</c> (C5 ghi rõ): file chính sách viết câu chữ riêng và ca giảm giờ thấp điểm liệt kê hai lý do (theo hạng rồi giảm cọc) còn mã C# chỉ một.
    /// </summary>
    private static object Comparable(DecisionResultDto result) => new
    {
        result.Status,
        result.Deposit,
        result.ExecutionType,
        result.FallbackUsed,
        result.ReasonCode,
        Recommendations = result.Recommendations.Select(recommendation => recommendation.Type).ToArray(),
        result.ApprovalExpiresAt
    };

    private WebApplicationFactory<Program> CreateLegacyHost() => CreateFactory(builder =>
    {
        foreach (var (key, value) in DeployStrategySettings)
        {
            builder.UseSetting(key, value);
        }

        builder.UseSetting("Tadss:Policies:Enabled", "false");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
        });
    });

    private async Task<DecisionResultDto> PostAsync(string name, HttpClient client)
    {
        var response = await PostDecisionAsync(Request(name), NewKey(), client: client);
        response.Status.Should().Be(HttpStatusCode.OK, response.Body);
        return response.Result;
    }

    private static string Request(string name) => DecisionRequests.Mutated(root =>
    {
        root["reservationId"] = Guid.NewGuid().ToString();
        var item = ContractSamples.Object(root["items"]?[0]);
        var customer = ContractSamples.Object(root["customer"]);
        var history = ContractSamples.Object(customer["history"]);
        var start = name.Contains("offpeak", StringComparison.Ordinal) ? OffPeakStart : PeakStart;
        item["startTime"] = DecisionRequests.Format(start);
        item["endTime"] = DecisionRequests.Format(start.AddHours(2));
        history["noShowCount"] = 0;

        switch (name)
        {
            case "platinum-peak":
                customer["tier"] = "PLATINUM";
                break;
            case "silver-peak" or "silver-offpeak-clean":
                customer["tier"] = "SILVER";
                break;
            case "standard-offpeak-clean":
                customer["tier"] = "STANDARD";
                break;
            case "standard-offpeak-noshow":
                customer["tier"] = "STANDARD";
                history["noShowCount"] = 1;
                break;
            case "guest-offpeak":
                customer["isGuest"] = true;
                customer["tier"] = "STANDARD";
                customer["customerId"] = null;
                customer["memberSince"] = null;
                break;
            case "high-value":
                item["price"] = DecisionRequests.HighValueTotalPrice + 100_000m;
                root["totalPrice"] = DecisionRequests.HighValueTotalPrice;
                break;
            case "no-show-history":
                history["noShowCount"] = 2;
                break;
            case "repeated-payment-expiry":
                history["paymentExpiredCount"] = 5;
                history["completedCount"] = 0;
                break;
            case "eur-routed-to-csharp":
                root["currency"] = "EUR";
                break;
        }
    });
}