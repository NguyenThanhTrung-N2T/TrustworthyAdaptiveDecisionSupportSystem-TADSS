using System.Text;
using System.Text.Json.Nodes;
using TADSS.Policy.Sets;

namespace TADSS.UnitTests.TestData;

/// <summary>Dựng <see cref="PolicySource"/> cho test bộ chính sách: bộ đi kèm image đọc từ đĩa, hoặc bộ trong bộ nhớ có manifest tự băm.</summary>
internal static class PolicySourceFactory
{
    /// <summary>Tên strategy C# đã đăng ký trong runtime.</summary>
    public static readonly IReadOnlySet<string> ExternalStrategies =
        new HashSet<string>(StringComparer.Ordinal) { "DefaultDecisionStrategy", "MockAlternativeDecisionStrategy" };

    /// <summary>Thư mục <c>policies/</c> đi kèm image.</summary>
    public static string ShippedDirectory => RepositoryPaths.Resolve("src", "TADSS.Runtime.Api", "policies");

    /// <summary>Bộ chính sách đi kèm image, đọc nguyên byte từ đĩa.</summary>
    public static PolicySource Shipped() => new(
        File.ReadAllBytes(Path.Combine(ShippedDirectory, ManifestParser.FileName)),
        Directory.EnumerateFiles(ShippedDirectory, "*.json")
            .Where(path => Path.GetFileName(path) != ManifestParser.FileName)
            .ToDictionary(path => Path.GetFileName(path), File.ReadAllBytes, StringComparer.Ordinal));

    /// <summary>Nội dung một file của bộ đi kèm image.</summary>
    public static string ShippedText(string fileName) => File.ReadAllText(Path.Combine(ShippedDirectory, fileName));

    /// <summary>
    /// Bộ trong bộ nhớ: <paramref name="policies"/> (tên file ⇒ nội dung) và <paramref name="routing"/>; manifest băm đúng mọi file
    /// rồi mới áp <paramref name="changeManifest"/> (để thử băm lệch, file thiếu...).
    /// </summary>
    public static PolicySource Create(
        IReadOnlyDictionary<string, string> policies,
        string routing,
        Action<JsonObject>? changeManifest = null,
        string currency = "VND")
    {
        var files = policies.ToDictionary(pair => pair.Key, pair => Encoding.UTF8.GetBytes(pair.Value), StringComparer.Ordinal);
        files["routing.json"] = Encoding.UTF8.GetBytes(routing);
        var manifest = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["setVersion"] = "test.1",
            ["currency"] = currency,
            ["routing"] = Entry("routing.json", files["routing.json"]),
            ["policies"] = new JsonArray(policies.Keys.Select(name => (JsonNode?)Entry(name, files[name])).ToArray())
        };
        changeManifest?.Invoke(manifest);
        return new PolicySource(Encoding.UTF8.GetBytes(manifest.ToJsonString()), files);
    }

    /// <summary>Bộ tối thiểu: một file chính sách <c>test-policy</c> làm default.</summary>
    public static PolicySource Minimal(Action<JsonObject>? changeManifest = null) => Create(
        new Dictionary<string, string> { ["test-policy.json"] = PolicyTestContext.MinimalJson().ToJsonString() },
        Routing("test-policy"),
        changeManifest);

    /// <summary><c>routing.json</c> chỉ có default.</summary>
    public static string Routing(string defaultStrategy) =>
        new JsonObject { ["schemaVersion"] = 1, ["default"] = defaultStrategy }.ToJsonString();

    private static JsonObject Entry(string path, byte[] bytes) =>
        new() { ["path"] = path, ["sha256"] = PolicySetBuilder.Sha256Hex(bytes) };
}
