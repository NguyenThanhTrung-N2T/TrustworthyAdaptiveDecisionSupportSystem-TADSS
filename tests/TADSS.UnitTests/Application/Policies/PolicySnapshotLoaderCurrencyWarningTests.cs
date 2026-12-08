using FluentAssertions;
using Microsoft.Extensions.Logging;
using TADSS.Application.Options;
using TADSS.Application.Policies;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.UnitTests.Application.Policies;

/// <summary>
/// UT-16: cảnh báo tiền tệ của <see cref="PolicySnapshotLoader"/> (spec 6D-A Task 9 / 10). Định tuyến có thể đưa đơn khác tiền tệ vào file chính sách thì bộ VẪN được kích hoạt
/// (không từ chối, metric <c>activated</c>) nhưng log một Warning: thí nghiệm có <c>when</c> không nhắc <c>currency</c>, hoặc <c>default</c> là chính sách mà không luật nào theo <c>currency</c>.
/// Bộ đi kèm image (luật <c>other-currency</c>) không bị cảnh báo.
/// </summary>
public class PolicySnapshotLoaderCurrencyWarningTests
{
    private static readonly string SecretBase64 = Convert.ToBase64String(Enumerable.Range(1, 32).Select(value => (byte)value).ToArray());

    private static readonly string OtherCurrencyRule =
        PolicyRoutingTableData.Rule("other-currency", "currency", "!=", "\"VND\"", PolicyLoaderHarness.DefaultCSharp);

    private static PolicyLoaderHarness Harness(string routing) => new(
        PolicySourceFactory.Create(
            new Dictionary<string, string> { ["test-policy.json"] = PolicyTestContext.MinimalJson().ToJsonString() },
            routing),
        new PolicyOptions { Enabled = true, ExperimentSecret = SecretBase64 });

    private static string Routing(string defaultStrategy, IReadOnlyList<string> rules, string? experiment = null) =>
        $$"""{ "schemaVersion": 1, "default": "{{defaultStrategy}}", "rules": [{{string.Join(',', rules)}}]{{(experiment is null ? string.Empty : ", \"experiment\": " + experiment)}} }""";

    private static IReadOnlyList<string> Arms() =>
    [
        PolicyRoutingTableData.Arm("low", "test-policy", 0, 5_000, 5_000),
        PolicyRoutingTableData.Arm("high", PolicyLoaderHarness.MockCSharp, 5_000, 10_000, 5_000)
    ];

    private static IReadOnlyList<string> Warnings(PolicyLoaderHarness harness) =>
        harness.Logger.Entries.Where(entry => entry.Level == LogLevel.Warning).Select(entry => entry.Message).ToArray();

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ShippedSet_LogsNoWarning()
    {
        using var harness = new PolicyLoaderHarness(PolicySourceFactory.Shipped());

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Activated);
        Warnings(harness).Should().BeEmpty("luật other-currency của bộ đi kèm image đã tách đơn khác tiền tệ");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ExperimentWithoutCurrencyInWhen_WarnsButActivates()
    {
        using var harness = Harness(Routing("test-policy", [OtherCurrencyRule], PolicyRoutingTableData.Experiment("customer", Arms())));

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Activated, "chỉ cảnh báo, không từ chối");
        Warnings(harness).Should().ContainSingle().Which.Should().Contain("thí nghiệm 'exp-1'").And.Contain("currency");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ExperimentWithOtherFieldInWhen_Warns()
    {
        using var harness = Harness(Routing("test-policy", [OtherCurrencyRule], PolicyRoutingTableData.Experiment("customer", "channel", "==", "\"ONLINE\"", Arms())));

        await harness.Loader.LoadAsync(CancellationToken.None);

        Warnings(harness).Should().ContainSingle().Which.Should().Contain("thí nghiệm 'exp-1'");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_ExperimentWithCurrencyInWhen_LogsNoWarning()
    {
        using var harness = Harness(Routing("test-policy", [OtherCurrencyRule], PolicyRoutingTableData.Experiment("customer", "currency", "==", "\"VND\"", Arms())));

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Activated);
        Warnings(harness).Should().BeEmpty();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_DefaultIsPolicyAndNoCurrencyRule_WarnsButActivates()
    {
        using var harness = Harness(Routing("test-policy", []));

        var outcome = await harness.Loader.LoadAsync(CancellationToken.None);

        outcome.Should().Be(PolicyReloadOutcome.Activated);
        Warnings(harness).Should().ContainSingle().Which.Should().Contain("POLICY_NOT_APPLICABLE");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_DefaultIsPolicyAndRuleOnOtherFieldOnly_Warns()
    {
        using var harness = Harness(Routing("test-policy", [PolicyRoutingTableData.Rule("online", "channel", "==", "\"ONLINE\"", PolicyLoaderHarness.DefaultCSharp)]));

        await harness.Loader.LoadAsync(CancellationToken.None);

        Warnings(harness).Should().ContainSingle();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoadAsync_DefaultIsCSharpStrategy_LogsNoWarning()
    {
        using var harness = Harness(Routing(PolicyLoaderHarness.DefaultCSharp, []));

        await harness.Loader.LoadAsync(CancellationToken.None);

        Warnings(harness).Should().BeEmpty("đơn mặc định đi strategy C# nên không vào chính sách");
    }

    /// <summary>Điều kiện lồng (<c>not</c>, <c>all</c>, <c>any</c>) đều được tính là có nhắc tới currency.</summary>
    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("""{ "not": { "field": "currency", "op": "==", "value": "VND" } }""")]
    [InlineData("""{ "all": [ { "field": "channel", "op": "==", "value": "ONLINE" }, { "any": [ { "field": "currency", "op": "!=", "value": "VND" }, { "field": "isPeak", "op": "==", "value": true } ] } ] }""")]
    public async Task LoadAsync_NestedConditionReferencingCurrency_LogsNoWarning(string when)
    {
        var rule = $$"""{ "name": "nested", "when": {{when}}, "strategy": "{{PolicyLoaderHarness.DefaultCSharp}}" }""";
        using var harness = Harness(Routing("test-policy", [rule]));

        await harness.Loader.LoadAsync(CancellationToken.None);

        Warnings(harness).Should().BeEmpty();
    }
}
