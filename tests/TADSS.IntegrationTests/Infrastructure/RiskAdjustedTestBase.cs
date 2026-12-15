using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Shared.DecisionContractSDK.DTOs.Decisions;
using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Abstractions.Persistence;
using TADSS.Infrastructure.Persistence.Entities;
using TADSS.Strategies.RiskAdjusted;
using TADSS.UnitTests.TestData;
using static TADSS.UnitTests.TestData.RiskAdjustedVectors;

namespace TADSS.IntegrationTests.Infrastructure;

/// <summary>
/// Lớp cơ sở cho IT-17 / FI-15: host TADSS thật (PostgreSQL + Redis thật) với <b>đúng <c>appsettings.json</c> và bảng rủi ro thật</b> (registry, router, shadow thật);
/// test chỉ cấp thêm cấu hình như người vận hành cấp bằng biến môi trường (<see cref="SetEnvironment"/>, tên dạng <c>Tadss__Routing__…</c>). Hai giai đoạn của
/// plan 6D-C Mục 3.4: <see cref="UseShadowPhase"/> (mọi khách đi Default, <c>RiskAdjusted</c> chạy shadow) và <see cref="UsePrimaryPhase"/> (khách có thiệt hại
/// đi <c>RiskAdjusted</c> qua luật <c>HasAdverseHistory</c>, Default chạy shadow — chỉ cho nhóm này vì shadow trùng strategy chính thì bị bỏ qua).
/// Test phải chọn cấu hình trước request đầu tiên (host dựng khi <see cref="DecisionApiTestBase.Api"/> được truy cập lần đầu).
/// </summary>
public abstract class RiskAdjustedTestBase : DecisionApiTestBase
{
    /// <summary>Tên strategy <c>RiskAdjusted</c>.</summary>
    protected const string RiskAdjusted = RiskAdjustedRequests.RiskAdjustedStrategy;

    /// <summary>Tên strategy <c>Default</c>.</summary>
    protected const string Default = RiskAdjustedRequests.DefaultStrategy;

    private static readonly TimeSpan SettleTimeout = TimeSpan.FromSeconds(10);

    private readonly Dictionary<string, string?> _settings = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Hạ tầng thật dùng chung.</summary>
    protected RiskAdjustedTestBase(TadssInfrastructureFixture infrastructure) : base(infrastructure)
    {
    }

    /// <inheritdoc />
    protected override IEnumerable<KeyValuePair<string, string?>> ConfigurationOverrides => _settings;

    /// <summary>
    /// Đặt cấu hình bằng tên biến môi trường (<c>__</c> là dấu phân cấp, như <c>EnvironmentVariablesConfigurationProvider</c> và compose deploy đọc).
    /// Không đặt thẳng biến môi trường của tiến trình để các test của collection không ảnh hưởng nhau.
    /// </summary>
    protected void SetEnvironment(params (string Name, string Value)[] variables)
    {
        foreach (var (name, value) in variables)
        {
            _settings[name.Replace("__", ConfigurationPath.KeyDelimiter, StringComparison.Ordinal)] = value;
        }
    }

    /// <summary>Giai đoạn shadow: quyết định thật là Default cho mọi khách, <c>RiskAdjusted</c> chạy shadow mọi request.</summary>
    protected void UseShadowPhase() => SetEnvironment(
        ("Tadss__Shadow__Enabled", "true"),
        ("Tadss__Shadow__Strategy", RiskAdjusted),
        ("Tadss__Shadow__SampleRate", "1"));

    /// <summary>Giai đoạn PRIMARY: luật <c>HasAdverseHistory</c> đưa khách có thiệt hại sang <c>RiskAdjusted</c>; Default chạy shadow.</summary>
    protected void UsePrimaryPhase() => SetEnvironment(
        ("Tadss__Routing__Rules__0__Name", "adverse-history"),
        ("Tadss__Routing__Rules__0__Strategy", RiskAdjusted),
        ("Tadss__Routing__Rules__0__When__HasAdverseHistory", "true"),
        ("Tadss__Shadow__Enabled", "true"),
        ("Tadss__Shadow__Strategy", Default),
        ("Tadss__Shadow__SampleRate", "1"));

    /// <summary>Gửi request của chân dung với khách và đơn mới (hoặc <paramref name="reservationId"/> cho trước); trả response và mã đơn.</summary>
    private protected async Task<(DecisionHttpResponse Response, Guid ReservationId)> PostPersonaAsync(
        RiskAdjustedRequests.Persona persona,
        string? idempotencyKey = null,
        DateTimeOffset? requestedAt = null,
        Guid? reservationId = null,
        HttpClient? client = null)
    {
        var reservation = reservationId ?? Guid.NewGuid();
        var response = await PostDecisionAsync(persona.Body(Guid.NewGuid(), reservation, requestedAt), idempotencyKey ?? NewKey(), client: client);
        response.Status.Should().Be(HttpStatusCode.OK, "request của {0}: {1}", persona.Code, response.Body);
        return (response, reservation);
    }

    /// <summary>Quyết định do <c>RiskAdjusted</c> trả, khớp kỳ vọng của <paramref name="vector"/>: trạng thái, mức và tiền cọc, mã lý do, <c>riskAssessment</c>.</summary>
    private protected static void AssertRiskAdjusted(DecisionResultDto result, RiskVector vector)
    {
        var expected = vector.Expected;
        result.StrategyName.Should().Be(RiskAdjusted, vector.Id);
        result.ExecutionType.Should().Be(ExecutionType.AUTOMATED, vector.Id);
        result.Status.Should().Be(expected.Status, vector.Id);
        AssertDeposit(result.Deposit, expected.Rate, expected.DepositAmount, vector.Id);
        if (!expected.Raised)
        {
            result.ReasonCode.Should().NotBe(RiskAdjustedDecisionStrategy.RiskAdjustedDepositReasonCode, vector.Id);
            result.RiskAssessment.Should().BeNull(vector.Id);
            return;
        }

        result.ReasonCode.Should().Be(RiskAdjustedDecisionStrategy.RiskAdjustedDepositReasonCode, vector.Id);
        var assessment = ContractSamples.Required(result.RiskAssessment);
        assessment.BaseDepositRate.Should().Be(vector.BaseRate, vector.Id);
        assessment.RiskScore.Should().Be(expected.CustomerP, vector.Id);
        assessment.AdverseCount.Should().Be(expected.AdverseCount, vector.Id);
        assessment.SettledCount.Should().Be(expected.SettledCount, vector.Id);
        assessment.CompletionsToBaseRate.Should().Be(expected.CompletionsToBase, vector.Id);
        result.Reasons.Should().Contain(line => line.Contains($"bảng {vector.Table} (SHA-256 "), vector.Id);
    }

    /// <summary>Quyết định do Default trả, bằng quyết định nền của <paramref name="vector"/> (trạng thái, mức cọc), không có <c>riskAssessment</c>.</summary>
    private protected static void AssertDefault(DecisionResultDto result, RiskVector vector)
    {
        result.StrategyName.Should().Be(Default, vector.Id);
        result.Status.Should().Be(vector.BaseStatus, vector.Id);
        if (vector.BaseRate is { } rate)
        {
            ContractSamples.Required(result.Deposit).Rate.Should().Be(rate, vector.Id);
        }
        else
        {
            result.Deposit.Should().BeNull(vector.Id);
        }

        result.RiskAssessment.Should().BeNull(vector.Id);
    }

    /// <summary>Bản ghi audit do <paramref name="strategyName"/> tạo, mức cọc bằng <paramref name="rate"/> và trạng thái gốc của strategy bằng <paramref name="status"/>.</summary>
    private protected static void AssertRow(DecisionExecutionEntity row, string strategyName, DecisionStatus status, decimal? rate, string because)
    {
        row.StrategyName.Should().Be(strategyName, because);
        row.StrategyStatus.Should().Be(status, because);
        row.DepositRate.Should().Be(rate, because);
        row.FallbackUsed.Should().BeFalse(because);
    }

    /// <summary>Chờ (polling, tối đa 10 giây) tới khi có ít nhất <paramref name="count"/> bản <c>SHADOW</c>; trả mọi bản <c>SHADOW</c> hiện có.</summary>
    protected async Task<List<DecisionExecutionEntity>> WaitForShadowAsync(int count)
    {
        var deadline = DateTime.UtcNow + SettleTimeout;
        while (true)
        {
            var shadows = (await ReadExecutionsAsync()).Where(row => row.Role == ExecutionRole.SHADOW).ToList();
            if (shadows.Count >= count)
            {
                return shadows;
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Chưa có đủ {count} bản SHADOW sau {SettleTimeout.TotalSeconds} giây (hiện có {shadows.Count}).");
            }

            await Task.Delay(50);
        }
    }

    /// <summary>Redis không có khóa cache nào của <c>RiskAdjusted</c> (strategy không cache vì quyết định phụ thuộc <c>requestedAt</c>).</summary>
    protected void AssertNoRiskAdjustedCacheKey() =>
        ReadCacheKeys().Should().NotContain(key => key.Contains(RiskAdjusted, StringComparison.Ordinal));

    private static void AssertDeposit(DepositDto? deposit, decimal? rate, decimal? amount, string because)
    {
        if (rate is null)
        {
            deposit.Should().BeNull(because);
            return;
        }

        var actual = ContractSamples.Required(deposit);
        actual.Rate.Should().Be(rate.Value, because);
        actual.Amount.Should().Be(amount, because);
    }
}
