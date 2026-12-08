using System.Globalization;
using System.Text;
using FluentAssertions;
using FluentAssertions.Equivalency;
using Shared.DecisionContractSDK.Domain;
using TADSS.Policy;
using TADSS.Policy.Documents;
using TADSS.Policy.Facts;
using TADSS.Policy.Parsing;
using TADSS.Strategies.Default;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Policy.Equivalence;

/// <summary>
/// UT-16 (O1a, phần lưới): file chính sách sinh từ tham số cho cùng quyết định với <see cref="DefaultDecisionStrategy"/> trên toàn lưới
/// đại diện (kèm ô khách không gửi lịch sử) ở bốn bộ tham số; file đi kèm image đúng là cấu hình deploy.
/// </summary>
public class DefaultPolicyEquivalenceTests
{
    private static readonly IReadOnlyDictionary<string, FieldType> NoMetadata = new Dictionary<string, FieldType>();

    public static TheoryData<string> Configurations() => new() { "deploy", "alternative", "code-default", "no-reject" };

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [MemberData(nameof(Configurations))]
    public async Task Decide_WholeGrid_MatchesCSharpDefault(string configuration)
    {
        var options = DefaultPolicyGrid.OptionsFor(configuration);
        var policy = Parse(PolicyJsonFactory.Default(options, "smashcourt-default", "2.2.0"));
        var inputs = DefaultPolicyGrid.All(includeMissingHistory: true).Select((reservation, index) => (Label(index, reservation), reservation));

        var (compared, mismatches) = await PolicyEquivalence.CompareAsync(
            new DefaultDecisionStrategy(options), new PolicyDecisionStrategy(policy, NoMetadata), inputs, DomainTestData.CreateContext());

        compared.Should().Be(ExpectedGridSize());
        mismatches.Should().BeEmpty("file chính sách phải cho cùng quyết định với strategy C# ({0} ca)", compared);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ShippedDefaultFile_MatchesDeployConfigurationOnWholeGrid()
    {
        var shipped = Parse(File.ReadAllText(RepositoryPaths.PolicyFile("smashcourt-default.json")));
        var deploy = DefaultPolicyGrid.OptionsFor("deploy");
        var inputs = DefaultPolicyGrid.All(includeMissingHistory: true).Select((reservation, index) => (Label(index, reservation), reservation));

        var (compared, mismatches) = await PolicyEquivalence.CompareAsync(
            new DefaultDecisionStrategy(deploy), new PolicyDecisionStrategy(shipped, NoMetadata), inputs, DomainTestData.CreateContext());

        compared.Should().Be(ExpectedGridSize());
        mismatches.Should().BeEmpty();
        shipped.Name.Should().Be("smashcourt-default");
        shipped.Version.Should().Be(new DefaultDecisionStrategy(deploy).StrategyVersion);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void ShippedDefaultFile_EqualsFactoryOutputForDeployOptions_IgnoringTexts()
    {
        var shipped = Parse(File.ReadAllText(RepositoryPaths.PolicyFile("smashcourt-default.json")));
        var fromOptions = Parse(PolicyJsonFactory.Default(DefaultPolicyGrid.OptionsFor("deploy"), "smashcourt-default", "2.2.0"));

        shipped.Should().BeEquivalentTo(fromOptions, options => options
            .RespectingRuntimeTypes()
            .Excluding((IMemberInfo member) => member.Name == nameof(GateRule.Reason) || member.Name == nameof(RecommendationSpec.Text)));
    }

    internal static PolicyDocument Parse(string json) =>
        PolicyDocumentParser.Parse(Encoding.UTF8.GetBytes(json), PolicyTestContext.Default());

    private static int ExpectedGridSize() =>
        DefaultPolicyGrid.Customers.Length * DefaultPolicyGrid.Starts.Length
        * (DefaultPolicyGrid.NoShows.Length * DefaultPolicyGrid.PaymentHistories.Length * DefaultPolicyGrid.Prices.Length
           + DefaultPolicyGrid.Prices.Length);

    private static string Label(int index, Reservation reservation)
    {
        var customer = reservation.Customer;
        var history = customer.History is { } h
            ? $"noShow={h.NoShowCount}, expired={h.PaymentExpiredCount}, completed={h.CompletedCount}"
            : "không lịch sử";
        return string.Create(CultureInfo.InvariantCulture,
            $"#{index} {(customer.IsGuest ? "GUEST" : customer.Tier.ToString())} {reservation.EarliestStart:yyyy-MM-dd HH:mm zzz} {reservation.TotalPrice} ({history})");
    }
}
