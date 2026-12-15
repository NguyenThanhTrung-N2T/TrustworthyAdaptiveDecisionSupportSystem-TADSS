using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using TADSS.Strategies.RiskAdjusted;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Strategies;

/// <summary>
/// UT-19: <see cref="RiskAdjustedStrategyOptions.Validate"/> bắt từng lỗi tham số / bảng với thông báo nêu khóa (bổ sung các ca qua cấu hình ở
/// <c>RiskAdjustedStrategyRegistrationTests</c>); SHA-256 của bảng (<see cref="RiskTable.ContentSha256"/>) không đổi khi JSON đổi thứ tự khóa,
/// thứ tự bộ đếm hay khoảng trắng, và đổi khi sửa một số đếm hay tiền tệ.
/// </summary>
public class RiskAdjustedStrategyOptionsTests
{
    private const string SmashTable = "smashcourt-v1";

    private static RiskCellOptions Cell(int n, int k) => new() { N = n, K = k };

    private static RiskLeadTimeCellsOptions Cells(RiskCellOptions? days8To30 = null, bool missingDays31To90 = false) => new()
    {
        Days0To7 = Cell(0, 0),
        Days8To30 = days8To30 ?? Cell(4, 1),
        Days31To90 = missingDays31To90 ? null : Cell(0, 0),
        Days91To180 = Cell(0, 0),
    };

    private static RiskTableOptions Table(
        string currency = "VND", List<string>? loss = null, List<string>? exposure = null, RiskCellOptions? root = null, bool missingRoot = false,
        RiskLeadTimeCellsOptions? cells = null, bool missingCells = false) => new()
    {
        Currency = currency,
        LossCounters = loss ?? ["NoShow", "LateCancelled"],
        ExposureCounters = exposure ?? ["Completed", "NoShow", "Cancelled", "LateCancelled"],
        Root = missingRoot ? null : root ?? Cell(100, 25),
        LeadTimeCells = missingCells ? null : cells ?? Cells(),
    };

    private static RiskAdjustedStrategyOptions Options(
        decimal pLo = 0.1m, decimal pHi = 0.4m, decimal rLo = 0.2m, decimal rHi = 0.8m, decimal m = 20m, decimal mCustomer = 5m,
        string active = "t", Dictionary<string, RiskTableOptions>? tables = null, int halfLifeDays = 180) => new()
    {
        ActiveTable = active, PLo = pLo, PHi = pHi, RLo = rLo, RHi = rHi, M = m, MCustomer = mCustomer, HalfLifeDays = halfLifeDays,
        Tables = tables ?? new Dictionary<string, RiskTableOptions>(StringComparer.OrdinalIgnoreCase) { ["t"] = Table() },
    };

    private static Dictionary<string, RiskTableOptions> One(RiskTableOptions table) => new(StringComparer.OrdinalIgnoreCase) { ["t"] = table };

    private static readonly Dictionary<string, (Func<RiskAdjustedStrategyOptions> Build, string Message)> InvalidCases = new()
    {
        ["PLo âm"] = (() => Options(pLo: -0.1m), "*PLo phải trong [0, 1]*"),
        ["PHi > 1"] = (() => Options(pHi: 1.1m), "*PHi phải trong [0, 1]*"),
        ["PLo = PHi"] = (() => Options(pLo: 0.4m), "*PLo phải nhỏ hơn PHi*"),
        ["RLo âm"] = (() => Options(rLo: -0.1m), "*RLo phải trong [0, 1]*"),
        ["RHi > 1"] = (() => Options(rHi: 1.5m), "*RHi phải trong [0, 1]*"),
        ["RLo 5 chữ số"] = (() => Options(rLo: 0.20001m), "*RLo không được có quá 4 chữ số*"),
        ["RLo > RHi"] = (() => Options(rLo: 0.9m), "*RLo phải ≤ RHi*"),
        ["M = 0"] = (() => Options(m: 0m), "*(Parameter 'M')*"),
        ["MCustomer âm"] = (() => Options(mCustomer: -1m), "*(Parameter 'MCustomer')*"),
        ["HalfLifeDays = 0"] = (() => Options(halfLifeDays: 0), "*HalfLifeDays phải > 0*(Parameter 'HalfLifeDays')*"),
        ["HalfLifeDays âm"] = (() => Options(halfLifeDays: -30), "*HalfLifeDays phải > 0*(Parameter 'HalfLifeDays')*"),
        ["Tables rỗng"] = (() => Options(tables: new(StringComparer.OrdinalIgnoreCase)), "*Tables phải có ít nhất một bảng*"),
        ["Id trùng hoa thường"] = (() => Options(tables: new(StringComparer.Ordinal) { ["t"] = Table(), ["T"] = Table() }), "*trùng id*"),
        ["Id rỗng"] = (() => Options(active: " ", tables: new(StringComparer.Ordinal) { [" "] = Table() }), "*Id bảng*rỗng*"),
        ["ActiveTable rỗng"] = (() => Options(active: ""), "*ActiveTable không được rỗng*"),
        ["ActiveTable lạ"] = (() => Options(active: "khong-co"), "*ActiveTable 'khong-co' không có trong Tables*"),
        ["Currency chữ thường"] = (() => Options(tables: One(Table(currency: "vnd"))), "*Tables:t:Currency*"),
        ["Currency 2 chữ"] = (() => Options(tables: One(Table(currency: "VN"))), "*Tables:t:Currency*"),
        ["LossCounters rỗng"] = (() => Options(tables: One(Table(loss: []))), "*Tables:t:LossCounters không được rỗng*"),
        ["ExposureCounters rỗng"] = (() => Options(tables: One(Table(exposure: []))), "*Tables:t:ExposureCounters không được rỗng*"),
        ["Bộ đếm lạ"] = (() => Options(tables: One(Table(loss: ["Refunded"]))), "*Tables:t:LossCounters chỉ được chứa*"),
        ["Bộ đếm trùng"] = (() => Options(tables: One(Table(exposure: ["Completed", "completed", "NoShow", "LateCancelled"]))), "*ExposureCounters không được có bộ đếm trùng*"),
        ["Loss ngoài Exposure"] = (() => Options(tables: One(Table(loss: ["PaymentExpired"]))), "*LossCounters phải nằm trong ExposureCounters*"),
        ["Root thiếu"] = (() => Options(tables: One(Table(missingRoot: true))), "*Tables:t:Root bị thiếu*"),
        ["Root N = 0"] = (() => Options(tables: One(Table(root: Cell(0, 0)))), "*Tables:t:Root:N phải > 0*"),
        ["Root K > N"] = (() => Options(tables: One(Table(root: Cell(10, 11)))), "*Tables:t:Root: K phải ≤ N*"),
        ["LeadTimeCells thiếu"] = (() => Options(tables: One(Table(missingCells: true))), "*Tables:t:LeadTimeCells bị thiếu*"),
        ["Một ô thiếu"] = (() => Options(tables: One(Table(cells: Cells(missingDays31To90: true)))), "*LeadTimeCells:Days31To90 bị thiếu*"),
        ["Ô âm"] = (() => Options(tables: One(Table(cells: Cells(days8To30: Cell(-1, 0))))), "*LeadTimeCells:Days8To30: N và K phải ≥ 0*"),
    };

    public static TheoryData<string> InvalidCaseNames
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var name in InvalidCases.Keys)
            {
                data.Add(name);
            }

            return data;
        }
    }

    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void Validate_ValidOptions_DoesNotThrow()
    {
        FluentActions.Invoking(() => Options().Validate()).Should().NotThrow();
        FluentActions.Invoking(() => Options(rLo: 0m, rHi: 0m).Validate()).Should().NotThrow("RLo = RHi được phép");
        FluentActions.Invoking(() => Options(active: "T").Validate()).Should().NotThrow("ActiveTable không phân biệt hoa thường");
    }

    [Theory]
    [Trait("CatalogId", "UT-19")]
    [MemberData(nameof(InvalidCaseNames))]
    public void Validate_InvalidOption_ThrowsNamingKey(string name)
    {
        var (build, message) = InvalidCases[name];

        FluentActions.Invoking(() => build().Validate()).Should().Throw<ArgumentException>().WithMessage(message);
    }

    private static readonly JsonNode SmashTableNode =
        (JsonNode.Parse(File.ReadAllText(RepositoryPaths.Resolve("src", "TADSS.Runtime.Api", "appsettings.json")))
            ?["Tadss"]?["Strategies"]?["RiskAdjusted"]?["Tables"]?[SmashTable])
        ?? throw new InvalidOperationException($"appsettings.json thiếu bảng {SmashTable}.");

    private static string Sha256Of(string json)
    {
        var options = new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build().Get<RiskTableOptions>()
            ?? throw new InvalidOperationException("JSON bảng rỗng.");
        return new RiskTable(SmashTable, options).ContentSha256;
    }

    // Đảo thứ tự mọi khóa và mọi mảng (kể cả thứ tự bộ đếm), giữ nguyên giá trị
    private static JsonNode? Reversed(JsonNode? node) => node switch
    {
        JsonObject obj => new JsonObject(obj.Reverse().Select(pair => KeyValuePair.Create(pair.Key, Reversed(pair.Value)))),
        JsonArray array => new JsonArray(array.Reverse().Select(Reversed).ToArray()),
        _ => node?.DeepClone(),
    };

    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void ContentSha256_ReorderedKeysCountersAndWhitespace_Unchanged()
    {
        var expected = new RiskTable(SmashTable, RiskAdjustedVectorStrategies.AppsettingsOptions.Tables[SmashTable]).ContentSha256;
        var compact = SmashTableNode.ToJsonString();
        var reordered = (Reversed(SmashTableNode) ?? throw new InvalidOperationException()).ToJsonString(new JsonSerializerOptions { WriteIndented = true });

        compact.Should().NotBe(reordered);
        expected.Should().MatchRegex("^[0-9a-f]{64}$");
        Sha256Of(compact).Should().Be(expected);
        Sha256Of("\n\n   " + reordered.Replace("\n", "\n\t ", StringComparison.Ordinal) + "  \n").Should().Be(expected);
    }

    [Theory]
    [Trait("CatalogId", "UT-19")]
    [InlineData("Root", "K")]
    [InlineData("Root", "N")]
    [InlineData("Days91To180", "N")]
    [InlineData("Days0To7", "N")]
    public void ContentSha256_OneCountChanged_Changes(string cell, string field)
    {
        var changed = SmashTableNode.DeepClone();
        var target = (cell == "Root" ? changed["Root"] : changed["LeadTimeCells"]?[cell]) ?? throw new InvalidOperationException(cell);
        target[field] = target[field]?.GetValue<int>() + 1;

        Sha256Of(changed.ToJsonString()).Should().NotBe(Sha256Of(SmashTableNode.ToJsonString()));
    }

    [Fact]
    [Trait("CatalogId", "UT-19")]
    public void ContentSha256_CurrencyOrCounterSetChanged_Changes()
    {
        var baseline = Sha256Of(SmashTableNode.ToJsonString());
        var currency = SmashTableNode.DeepClone();
        currency["Currency"] = "EUR";
        var counters = SmashTableNode.DeepClone();
        counters["LossCounters"] = new JsonArray("NoShow");

        Sha256Of(currency.ToJsonString()).Should().NotBe(baseline);
        Sha256Of(counters.ToJsonString()).Should().NotBe(baseline);
    }
}
