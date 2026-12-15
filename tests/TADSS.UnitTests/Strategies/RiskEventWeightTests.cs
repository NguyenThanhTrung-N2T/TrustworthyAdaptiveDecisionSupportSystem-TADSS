using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using TADSS.Strategies.RiskAdjusted;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Strategies;

/// <summary>
/// UT-18 phần thời gian (T26): trọng số <see cref="RiskEventWeight.Of"/> trùng từng chữ số với <c>tools/evidence/risk_table.py::event_weight</c>
/// trên <c>RiskEventWeightVectors.json</c> (biên tuổi 0 / 1 tick / quanh 1, 2, 63, 64 nửa đời / <c>long.MaxValue</c> cho tám nửa đời, cộng 1.000 cặp
/// ngẫu nhiên có seed), các giá trị đúng tuyệt đối ở biên, đơn điệu theo tuổi và sai số so với <c>Math.Pow</c> dưới một đơn vị chữ số thứ 12.
/// </summary>
public class RiskEventWeightTests
{
    private const long TicksPerDay = 864_000_000_000;

    private static IReadOnlyList<(long AgeTicks, int HalfLifeDays, decimal Weight)> PythonVectors()
    {
        using var json = JsonDocument.Parse(File.ReadAllText(RepositoryPaths.Resolve("tests", "TADSS.UnitTests", "TestData", "RiskEventWeightVectors.json")));
        return json.RootElement.GetProperty("cases").EnumerateArray()
            .Select(item => (
                item.GetProperty("ageTicks").GetInt64(),
                item.GetProperty("halfLifeDays").GetInt32(),
                decimal.Parse(item.GetProperty("weight").GetString() ?? string.Empty, NumberStyles.Number, CultureInfo.InvariantCulture)))
            .ToList();
    }

    [Fact]
    [Trait("CatalogId", "UT-18")]
    public void Of_PythonVectors_MatchEveryDigit()
    {
        var vectors = PythonVectors();

        var mismatches = vectors
            .Where(vector => RiskEventWeight.Of(vector.AgeTicks, vector.HalfLifeDays) != vector.Weight)
            .Select(vector => $"{vector.AgeTicks}/{vector.HalfLifeDays}: C# {RiskEventWeight.Of(vector.AgeTicks, vector.HalfLifeDays)} ≠ Python {vector.Weight}")
            .ToList();

        vectors.Should().HaveCountGreaterThan(1000);
        mismatches.Should().BeEmpty();
    }

    [Theory]
    [Trait("CatalogId", "UT-18")]
    [InlineData(0L, 180, "1")]
    [InlineData(180 * TicksPerDay, 180, "0.5")]
    [InlineData(360 * TicksPerDay, 180, "0.25")]
    [InlineData(64 * 180 * TicksPerDay, 180, "0")]
    [InlineData(long.MaxValue, 1, "0")]
    [InlineData(1L, 1, "0.999999999999")]
    public void Of_Boundaries_ReturnExactValues(long ageTicks, int halfLifeDays, string expected) =>
        RiskEventWeight.Of(ageTicks, halfLifeDays).Should().Be(decimal.Parse(expected, CultureInfo.InvariantCulture));

    [Theory]
    [Trait("CatalogId", "UT-18")]
    [InlineData(-1L, 180)]
    [InlineData(0L, 0)]
    [InlineData(0L, -5)]
    public void Of_InvalidArguments_Throw(long ageTicks, int halfLifeDays) =>
        FluentActions.Invoking(() => RiskEventWeight.Of(ageTicks, halfLifeDays)).Should().Throw<ArgumentOutOfRangeException>();

    [Fact]
    [Trait("CatalogId", "UT-18")]
    public void Of_OlderEvent_NeverWeighsMoreAndStaysCloseToPow()
    {
        var random = new Random(20261215);
        foreach (var halfLife in new[] { 1, 30, 180, 730, 36_500 })
        {
            var previous = 1m;
            for (var age = 0L; age <= 70L * halfLife * TicksPerDay; age += (long)(random.NextDouble() * halfLife * TicksPerDay / 3) + 1)
            {
                var weight = RiskEventWeight.Of(age, halfLife);
                var exact = Math.Pow(0.5, (double)age / (halfLife * (double)TicksPerDay));

                weight.Should().BeLessThanOrEqualTo(previous, $"tuổi {age}, nửa đời {halfLife}");
                Math.Abs((double)weight - exact).Should().BeLessThan(6e-13, $"tuổi {age}, nửa đời {halfLife}");
                previous = weight;
            }
        }
    }
}
