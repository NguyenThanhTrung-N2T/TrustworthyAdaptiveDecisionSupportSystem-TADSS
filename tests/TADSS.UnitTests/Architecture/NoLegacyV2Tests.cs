using System.Text.RegularExpressions;
using FluentAssertions;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Architecture;

/// <summary>
/// UT-09 / CT-05: contract v2 đã được v3 thay hẳn (P6-86), chặn v2 quay lại như <see cref="NoLegacyV1Tests"/> chặn v1 — mã nguồn
/// <c>src/</c> không còn route <c>api/v2</c> hay đường dẫn tới <c>openapi-v2.yaml</c> / <c>schemas/v2</c>; thư mục <c>docs/contracts/</c> không còn
/// <c>openapi-v2.yaml</c>, <c>schemas/v2/</c>, và các tạo tác máy đọc (OpenAPI, JSON schema, baseline) không trỏ về v2. Không quét tài liệu
/// lịch sử (spec, planning, report) và văn xuôi <c>INTEGRATION_SPEC.md</c>, nơi nhắc v2 là hợp lệ.
/// </summary>
public class NoLegacyV2Tests
{
    /// <summary>Chuỗi đánh dấu v2 không được xuất hiện trong mã nguồn hay tạo tác contract.</summary>
    private static readonly string[] LegacyMarkers = ["api/v2", "openapi-v2", "schemas/v2"];

    /// <summary>Đuôi file nguồn được quét trong <c>src/</c> (không đọc file cấu hình bí mật của Development).</summary>
    private static readonly string[] SourceExtensions = [".cs", ".csproj", ".props"];

    [Fact]
    [Trait("CatalogId", "UT-09")]
    public void SourceTree_HasNoV2RouteOrArtifactPath()
    {
        var root = RepositoryPaths.Resolve("src");
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(root, path))
            .Where(path => SourceExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            .Append(Path.Combine(root, "TADSS.Runtime.Api", "appsettings.json"))
            .ToList();

        files.Should().HaveCountGreaterThan(50, "test không được pass rỗng khi không tìm thấy file nguồn");
        Violations(root, files).Should().BeEmpty("src/ không được còn route api/v2 hay đường dẫn tới tạo tác contract v2");
    }

    [Fact]
    [Trait("CatalogId", "UT-09")]
    public void ContractFolder_HasNoV2Artifacts()
    {
        File.Exists(RepositoryPaths.Resolve("docs", "contracts", "openapi-v2.yaml")).Should().BeFalse("openapi-v2.yaml đã được thay bằng openapi-v3.yaml");
        Directory.Exists(RepositoryPaths.Resolve("docs", "contracts", "schemas", "v2")).Should().BeFalse("schemas/v2 đã được thay bằng schemas/v3");
        File.Exists(RepositoryPaths.Resolve("docs", "contracts", "openapi-v3.yaml")).Should().BeTrue();
        Directory.EnumerateFiles(RepositoryPaths.Resolve("docs", "contracts", "schemas", "v3"), "*.schema.json").Should().HaveCount(8);
    }

    [Fact]
    [Trait("CatalogId", "UT-09")]
    public void ContractArtifacts_DoNotReferenceV2()
    {
        var root = RepositoryPaths.Resolve("docs", "contracts");
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(path => !string.Equals(Path.GetExtension(path), ".md", StringComparison.OrdinalIgnoreCase))
            .ToList();

        files.Should().HaveCountGreaterThan(9, "openapi-v3.yaml, baseline và tám schema phải được quét");
        Violations(root, files).Should().BeEmpty("tạo tác contract máy đọc chỉ mô tả v3");
    }

    /// <summary>
    /// Từ <c>v2</c>/<c>V2</c> đứng riêng (<c>\b</c> hai phía): bắt <c>v2</c>, <c>/api/v2/</c>, <c>schemas/v2</c>, <c>v2.0.0</c>, "Request v2" nhưng không bắt
    /// token chỉ chứa chuỗi đó bên trong (<c>uv2</c>, <c>v20</c>, <c>v2x</c>, định danh <c>FooV2Bar</c>), UUID/hex (không có chữ <c>v</c>) hay phiên bản
    /// strategy dạng <c>2.0.0</c> (không có tiền tố <c>v</c>).
    /// </summary>
    private static readonly Regex StandaloneV2Word = new(@"\b[vV]2\b", RegexOptions.CultureInvariant);

    /// <summary>
    /// Tài liệu contract sinh ra / viết cho máy (<c>openapi-v3.yaml</c>, <c>schemas/v3/*.json</c>) không còn chữ "v2" đứng riêng nào — kể cả trong
    /// mô tả lấy từ XML doc của controller/DTO. Không áp cho <c>baseline_public_api.txt</c> (header ghi lại mốc thay thế v2.0.0, là lịch sử có chủ đích).
    /// </summary>
    [Fact]
    [Trait("CatalogId", "UT-09")]
    public void GeneratedContractDocuments_HaveNoStandaloneV2Word()
    {
        var root = RepositoryPaths.Resolve("docs", "contracts");
        var files = Directory.EnumerateFiles(Path.Combine(root, "schemas", "v3"), "*.json")
            .Append(Path.Combine(root, "openapi-v3.yaml"))
            .ToList();

        var violations = files
            .SelectMany(path => File.ReadAllLines(path)
                .Select((line, index) => (Line: line, Number: index + 1))
                .Where(item => StandaloneV2Word.IsMatch(item.Line))
                .Select(item => $"{Path.GetRelativePath(root, path)}:{item.Number}: {item.Line.Trim()}"))
            .ToList();

        files.Should().HaveCount(9);
        violations.Should().BeEmpty("mô tả trong tài liệu contract v3 không được gọi body hay contract là v2");
    }

    [Theory]
    [Trait("CatalogId", "UT-09")]
    [InlineData("description: Request v2 (INTEGRATION_SPEC §3.3).", true)]
    [InlineData("/api/v2/decisions", true)]
    [InlineData("contract V2", true)]
    [InlineData("version: v2.0.0", true)]
    [InlineData("strategyVersion: 2.0.0", false)]
    [InlineData("uv2 v20 v2x FooV2Bar", false)]
    [InlineData("0f9c7e5a-0000-4000-8000-00000000d001", false)]
    public void StandaloneV2Word_MatchesOnlyStandaloneToken(string text, bool expected)
    {
        StandaloneV2Word.IsMatch(text).Should().Be(expected);
    }

    private static List<string> Violations(string root, IEnumerable<string> files) => files
        .SelectMany(path =>
        {
            var text = File.ReadAllText(path);
            return LegacyMarkers
                .Where(marker => text.Contains(marker, StringComparison.OrdinalIgnoreCase))
                .Select(marker => $"{Path.GetRelativePath(root, path)}: '{marker}'");
        })
        .OrderBy(item => item, StringComparer.Ordinal)
        .ToList();

    private static bool IsBuildOutput(string root, string path)
    {
        var parts = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts.Any(part => part is "bin" or "obj" or "TestResults");
    }
}
