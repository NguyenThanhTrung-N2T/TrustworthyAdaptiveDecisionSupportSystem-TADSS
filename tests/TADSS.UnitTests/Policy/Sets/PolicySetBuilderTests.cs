using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using TADSS.Policy.Sets;
using TADSS.Policy.Validation;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Policy.Sets;

/// <summary>UT-16: dựng bộ chính sách qua bốn bước kiểm (K7) và bộ đi kèm image.</summary>
public class PolicySetBuilderTests
{
    private static readonly IReadOnlySet<string> External = PolicySourceFactory.ExternalStrategies;

    private static IReadOnlyList<PolicyValidationError> Errors(PolicySource source, bool secret = false) =>
        FluentActions.Invoking(() => PolicySetBuilder.Build(source, External, secret))
            .Should().Throw<PolicyValidationException>().Which.Errors;

    private static string Policy(Action<JsonObject> change)
    {
        var json = PolicyTestContext.MinimalJson();
        change(json);
        return json.ToJsonString();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Build_ShippedSet_IsValid_AndContentReproducesHashes()
    {
        var source = PolicySourceFactory.Shipped();

        var set = PolicySetBuilder.Build(source, External, experimentSecretConfigured: false);

        set.SetVersion.Should().Be(set.Manifest.SetVersion);
        set.Policies.Select(policy => policy.Name).Should().Equal("smashcourt-default", "smashcourt-mock");
        set.Routing.Default.Should().Be("smashcourt-default");
        set.ContentSha256.Should().Be(PolicySetBuilder.Sha256Hex(source.ManifestBytes));
        set.RoutingSha256.Should().Be(set.Manifest.Routing.Sha256);

        // Nội dung lưu policy_sets là nguyên văn: băm lại ra đúng băm trong manifest và đúng ContentSha256.
        var content = JsonNode.Parse(set.ContentJson) ?? throw new InvalidOperationException("ContentJson rỗng.");
        PolicySetBuilder.Sha256Hex(Encoding.UTF8.GetBytes(content["manifest"]?.GetValue<string>() ?? string.Empty)).Should().Be(set.ContentSha256);
        foreach (var entry in set.Manifest.Policies.Append(set.Manifest.Routing))
        {
            var text = content["files"]?[entry.Path]?.GetValue<string>() ?? string.Empty;
            PolicySetBuilder.Sha256Hex(Encoding.UTF8.GetBytes(text)).Should().Be(entry.Sha256, entry.Path);
        }
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void ShippedManifest_HashesMatchFiles_AndFilesUseLf()
    {
        var source = PolicySourceFactory.Shipped();
        var manifest = ManifestParser.Parse(source.ManifestBytes);

        foreach (var entry in manifest.Policies.Append(manifest.Routing))
        {
            PolicySetBuilder.Sha256Hex(source.Files[entry.Path]).Should().Be(entry.Sha256,
                "manifest.json phải được cập nhật băm mỗi khi sửa {0} (sha256sum)", entry.Path);
            source.Files[entry.Path].Should().NotContain((byte)'\r', "file chính sách cố định LF (.gitattributes) để băm khớp giữa Windows và Linux");
        }
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Build_FileChangedAfterManifest_ReportsHashMismatch()
    {
        var source = PolicySourceFactory.Minimal();
        var tampered = new Dictionary<string, byte[]>(source.Files) { ["test-policy.json"] = Encoding.UTF8.GetBytes(Policy(j => j["version"] = "9.9.9")) };

        Errors(source with { Files = tampered }).Should().ContainSingle(e => e.Path == "manifest.json:$.policies[0].sha256");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Build_FileMissing_ReportsPath()
    {
        var source = PolicySourceFactory.Minimal();
        var files = source.Files.Where(pair => pair.Key != "test-policy.json").ToDictionary(pair => pair.Key, pair => pair.Value);

        Errors(source with { Files = files }).Should().Contain(e => e.Path == "manifest.json:$.policies[0].path");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Build_InvalidPolicyFile_ErrorsPrefixedWithFileName()
    {
        var source = PolicySourceFactory.Create(
            new Dictionary<string, string> { ["test-policy.json"] = Policy(j => j["bounds"] = new JsonObject { ["floor"] = 2, ["ceiling"] = 1 }) },
            PolicySourceFactory.Routing("test-policy"));

        Errors(source).Should().Contain(e => e.Path == "test-policy.json:$.bounds.floor").And.Contain(e => e.Path == "test-policy.json:$.bounds");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Build_CurrencyDiffersFromManifest_IsRejected()
    {
        var source = PolicySourceFactory.Create(
            new Dictionary<string, string> { ["test-policy.json"] = Policy(j => j["currency"] = "EUR") },
            PolicySourceFactory.Routing("test-policy"));

        Errors(source).Should().ContainSingle(e => e.Path == "test-policy.json:$.currency");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Build_DuplicatePolicyName_IsRejected()
    {
        var source = PolicySourceFactory.Create(
            new Dictionary<string, string>
            {
                ["a.json"] = PolicyTestContext.MinimalJson().ToJsonString(),
                ["b.json"] = PolicyTestContext.MinimalJson().ToJsonString()
            },
            PolicySourceFactory.Routing("test-policy"));

        Errors(source).Should().ContainSingle(e => e.Path == "b.json:$.name");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Build_PolicyNamedLikeCSharpStrategy_IsRejected()
    {
        var source = PolicySourceFactory.Create(
            new Dictionary<string, string> { ["x.json"] = Policy(j => j["name"] = "defaultdecisionstrategy") },
            PolicySourceFactory.Routing("defaultdecisionstrategy"),
            changeManifest: null);
        var external = new HashSet<string>(External, StringComparer.Ordinal) { "defaultdecisionstrategy" };

        FluentActions.Invoking(() => PolicySetBuilder.Build(source, external, false))
            .Should().Throw<PolicyValidationException>().Which.Errors.Should().ContainSingle(e => e.Path == "x.json:$.name");
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("""{ "schemaVersion": 1, "default": "missing-policy" }""", "routing.json:$.default")]
    [InlineData("""{ "schemaVersion": 1, "default": "test-policy", "rules": [ { "name": "eur", "when": { "field": "currency", "op": "==", "value": "EUR" }, "strategy": "NoSuchStrategy" } ] }""", "routing.json:$.rules[0].strategy")]
    [InlineData("""{ "schemaVersion": 1, "default": "test-policy", "rules": [ { "name": "a", "when": { "field": "isPeak", "op": "==", "value": true }, "strategy": "DefaultDecisionStrategy" }, { "name": "a", "when": { "field": "isPeak", "op": "==", "value": false }, "strategy": "DefaultDecisionStrategy" } ] }""", "routing.json:$.rules[1].name")]
    public void Build_RoutingLinkErrors_ReportPath(string routing, string expectedPath)
    {
        var source = PolicySourceFactory.Create(
            new Dictionary<string, string> { ["test-policy.json"] = PolicyTestContext.MinimalJson().ToJsonString() }, routing);

        Errors(source).Should().ContainSingle(e => e.Path == expectedPath);
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(0, 5000, 1000, 4000, 9000, 100, true, "routing.json:$.experiment.arms[1]")]
    [InlineData(0, 5000, 6000, 5000, 9000, 100, true, "routing.json:$.experiment.arms[0].active")]
    [InlineData(0, 10001, 10, 0, 0, 0, true, "routing.json:$.experiment.arms[0]")]
    [InlineData(0, 5000, 1000, 5000, 10000, 1000, false, "routing.json:$.experiment")]
    public void Build_ExperimentErrors_ReportPath(int s0, int e0, int a0, int s1, int e1, int a1, bool secret, string expectedPath)
    {
        var arms = new JsonArray(new JsonObject { ["name"] = "control", ["strategy"] = "test-policy", ["rangeStart"] = s0, ["rangeEnd"] = e0, ["active"] = a0 });
        if (e1 > 0)
        {
            arms.Add(new JsonObject { ["name"] = "candidate", ["strategy"] = "DefaultDecisionStrategy", ["rangeStart"] = s1, ["rangeEnd"] = e1, ["active"] = a1 });
        }

        var routing = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["default"] = "test-policy",
            ["experiment"] = new JsonObject
            {
                ["id"] = "deposit-ab", ["salt"] = "s1", ["hashVersion"] = "HMAC-SHA256-v1", ["unit"] = "customer", ["arms"] = arms
            }
        };
        var source = PolicySourceFactory.Create(
            new Dictionary<string, string> { ["test-policy.json"] = PolicyTestContext.MinimalJson().ToJsonString() }, routing.ToJsonString());

        Errors(source, secret).Should().ContainSingle(e => e.Path == expectedPath);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Build_ManifestDeclarations_EnableMetadataAndReasonCodes()
    {
        var policy = Policy(j =>
        {
            PolicyTestContext.Item(j, "base", 0)["when"] = JsonNode.Parse("""{ "field": "metadata.market_segment", "op": "==", "value": "Corporate" }""");
            PolicyTestContext.Item(j, "base", 0)["reasonCode"] = "GROUP_DEPOSIT";
        });
        var files = new Dictionary<string, string> { ["test-policy.json"] = policy };

        Errors(PolicySourceFactory.Create(files, PolicySourceFactory.Routing("test-policy")))
            .Select(e => e.Path).Should().BeEquivalentTo("test-policy.json:$.base[0].when.field");

        var declared = PolicySourceFactory.Create(files, PolicySourceFactory.Routing("test-policy"), manifest =>
        {
            manifest["reasonCodes"] = new JsonArray("GROUP_DEPOSIT");
            manifest["metadataKeys"] = new JsonObject { ["market_segment"] = "text" };
        });
        PolicySetBuilder.Build(declared, External, false).Manifest.MetadataKeys.Should().ContainKey("market_segment");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Build_ErrorsAcrossFiles_AreAllReported()
    {
        var source = PolicySourceFactory.Create(
            new Dictionary<string, string>
            {
                ["a.json"] = Policy(j => j["currency"] = "EUR"),
                ["b.json"] = Policy(j => { j["name"] = "other-policy"; j["schemaVersion"] = 2; })
            },
            PolicySourceFactory.Routing("ghost"));

        Errors(source).Select(e => e.Path).Should().BeEquivalentTo("a.json:$.currency", "b.json:$.schemaVersion", "routing.json:$.default");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Build_ContentSha256_ChangesWhenAnyFileChanges()
    {
        var before = PolicySetBuilder.Build(PolicySourceFactory.Minimal(), External, false);
        var after = PolicySetBuilder.Build(PolicySourceFactory.Create(
            new Dictionary<string, string> { ["test-policy.json"] = Policy(j => j["version"] = "1.0.1") },
            PolicySourceFactory.Routing("test-policy")), External, false);

        after.ContentSha256.Should().NotBe(before.ContentSha256);
        after.RoutingSha256.Should().Be(before.RoutingSha256);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Build_FileWithUtf8Bom_IsAccepted()
    {
        var bom = Encoding.UTF8.GetPreamble();
        var policyBytes = bom.Concat(Encoding.UTF8.GetBytes(PolicyTestContext.MinimalJson().ToJsonString())).ToArray();
        var routingBytes = Encoding.UTF8.GetBytes(PolicySourceFactory.Routing("test-policy"));
        var manifest = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schemaVersion = 1, setVersion = "bom.1", currency = "VND",
            routing = new { path = "routing.json", sha256 = PolicySetBuilder.Sha256Hex(routingBytes) },
            policies = new[] { new { path = "test-policy.json", sha256 = PolicySetBuilder.Sha256Hex(policyBytes) } }
        });

        var set = PolicySetBuilder.Build(
            new PolicySource(bom.Concat(manifest).ToArray(), new Dictionary<string, byte[]> { ["test-policy.json"] = policyBytes, ["routing.json"] = routingBytes }),
            External, false);

        set.Policies.Should().ContainSingle();
    }
}
