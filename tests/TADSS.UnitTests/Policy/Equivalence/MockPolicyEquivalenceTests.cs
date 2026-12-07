using System.Globalization;
using FluentAssertions;
using FluentAssertions.Equivalency;
using Shared.DecisionContractSDK.Domain;
using TADSS.Policy;
using TADSS.Policy.Documents;
using TADSS.Policy.Facts;
using TADSS.Strategies.MockAlternative;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Policy.Equivalence;

/// <summary>UT-16 (O1a, phần lưới): file chính sách tương đương <see cref="MockAlternativeDecisionStrategy"/> (giờ × giá × khách).</summary>
public class MockPolicyEquivalenceTests
{
    private static readonly IReadOnlyDictionary<string, FieldType> NoMetadata = new Dictionary<string, FieldType>();
    private static readonly decimal[] Prices = [0m, 228_000m, 1_499_999m, 1_500_000m, 1_500_001m, 1_999_999m, 3_000_000m];

    public static TheoryData<string> Configurations() => new() { "code-default", "alternative" };

    private static MockAlternativeStrategyOptions OptionsFor(string configuration) => configuration switch
    {
        "code-default" => new MockAlternativeStrategyOptions(),
        _ => new MockAlternativeStrategyOptions { HighValueThreshold = 1_999_999m, PeakDepositRate = 0.6m, OffPeakDepositRate = 0.2525m }
    };

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [MemberData(nameof(Configurations))]
    public async Task Decide_WholeGrid_MatchesCSharpMock(string configuration)
    {
        var options = OptionsFor(configuration);
        var policy = DefaultPolicyEquivalenceTests.Parse(PolicyJsonFactory.Mock(options, "smashcourt-mock", "2.0.0"));

        var (compared, mismatches) = await PolicyEquivalence.CompareAsync(
            new MockAlternativeDecisionStrategy(options), new PolicyDecisionStrategy(policy, NoMetadata), Inputs(), DomainTestData.CreateContext());

        compared.Should().Be(DefaultPolicyGrid.Starts.Length * Prices.Length * 2);
        mismatches.Should().BeEmpty();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void ShippedMockFile_EqualsFactoryOutputForCodeDefaults_IgnoringTexts()
    {
        var shipped = DefaultPolicyEquivalenceTests.Parse(File.ReadAllText(RepositoryPaths.PolicyFile("smashcourt-mock.json")));
        var fromOptions = DefaultPolicyEquivalenceTests.Parse(PolicyJsonFactory.Mock(new MockAlternativeStrategyOptions(), "smashcourt-mock", "2.0.0"));

        shipped.Should().BeEquivalentTo(fromOptions, options => options
            .RespectingRuntimeTypes()
            .Excluding((IMemberInfo member) => member.Name == nameof(GateRule.Reason) || member.Name == nameof(RecommendationSpec.Text)));
        shipped.Version.Should().Be(new MockAlternativeDecisionStrategy(new MockAlternativeStrategyOptions()).StrategyVersion);
    }

    private static IEnumerable<(string Label, Reservation Reservation)> Inputs()
    {
        foreach (var start in DefaultPolicyGrid.Starts)
        foreach (var price in Prices)
        foreach (var guest in new[] { true, false })
        {
            var customer = guest ? DomainTestData.CreateGuest() : DomainTestData.CreateMember();
            var item = DomainTestData.CreateItem(DateTimeOffset.Parse(start, CultureInfo.InvariantCulture));
            yield return ($"{start} {price} guest={guest}", DomainTestData.CreateReservation(items: [item], customer: customer, totalPrice: price));
        }
    }
}
