using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Hosting;
using TADSS.Application.Options;
using TADSS.Infrastructure.Policies;
using TADSS.Policy.Sets;
using Xunit;

namespace TADSS.UnitTests.Infrastructure.Policies;

/// <summary>
/// UT-16: <see cref="FilePolicySourceReader"/> trên thư mục tạm thật — đọc <c>manifest.json</c> rồi CHỈ các file nó liệt kê, nguyên văn từng byte
/// (LF, BOM), từ chối đường dẫn ra ngoài thư mục bằng lỗi có nêu đường dẫn, báo thiếu file rõ ràng và chịu được file đang bị ghi (khóa ngắn).
/// </summary>
public sealed class FilePolicySourceReaderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "tadss-reader-" + Guid.NewGuid().ToString("N"));

    public FilePolicySourceReaderTests()
    {
        Directory.CreateDirectory(_directory);
    }

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    private FilePolicySourceReader CreateReader(string? directory = null, string? contentRoot = null) =>
        new(Microsoft.Extensions.Options.Options.Create(new PolicyOptions { Enabled = true, Directory = directory ?? _directory }),
            new FakeEnvironment(contentRoot ?? _directory),
            TimeProvider.System);

    private static string Manifest(params string[] policies) =>
        "{\"routing\":{\"path\":\"routing.json\",\"sha256\":\"x\"},\"policies\":[" +
        string.Join(',', policies.Select(path => $"{{\"path\":{JsonSerializer.Serialize(path)},\"sha256\":\"x\"}}")) + "]}";

    private void Write(string name, string content) => File.WriteAllBytes(Path.Combine(_directory, name), Encoding.UTF8.GetBytes(content));

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ReadAsync_ValidSet_ReadsManifestAndOnlyListedFiles()
    {
        Write("manifest.json", Manifest("a.json", "b.json"));
        Write("routing.json", "{ \"r\": 1 }");
        Write("a.json", "{ \"a\": 1 }");
        Write("b.json", "{ \"b\": 1 }");
        Write("unlisted.json", "{ \"x\": 1 }");

        var source = await CreateReader().ReadAsync(CancellationToken.None);

        source.Files.Keys.Should().BeEquivalentTo("routing.json", "a.json", "b.json");
        source.ManifestBytes.Should().Equal(File.ReadAllBytes(Path.Combine(_directory, "manifest.json")));
        Encoding.UTF8.GetString(source.Files["a.json"]).Should().Be("{ \"a\": 1 }");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ReadAsync_ContentWithLfBomAndCrlf_ReturnsExactBytes()
    {
        var lf = new byte[] { (byte)'{', (byte)'\n', (byte)'}', (byte)'\n' };
        var bom = new byte[] { 0xEF, 0xBB, 0xBF, (byte)'{', (byte)'}' };
        var crlf = new byte[] { (byte)'{', (byte)'\r', (byte)'\n', (byte)'}' };
        Write("manifest.json", Manifest("a.json", "b.json"));
        File.WriteAllBytes(Path.Combine(_directory, "routing.json"), lf);
        File.WriteAllBytes(Path.Combine(_directory, "a.json"), bom);
        File.WriteAllBytes(Path.Combine(_directory, "b.json"), crlf);

        var source = await CreateReader().ReadAsync(CancellationToken.None);

        source.Files["routing.json"].Should().Equal(lf);
        source.Files["a.json"].Should().Equal(bom, "BOM giữ nguyên: bộ dựng mã băm và bộ đọc JSON tự xử lý BOM");
        source.Files["b.json"].Should().Equal(crlf, "không đổi dấu xuống dòng");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ReadAsync_ManifestWithBom_StillListsFiles()
    {
        var manifest = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(Manifest("a.json"))).ToArray();
        File.WriteAllBytes(Path.Combine(_directory, "manifest.json"), manifest);
        Write("routing.json", "{}");
        Write("a.json", "{}");

        var source = await CreateReader().ReadAsync(CancellationToken.None);

        source.ManifestBytes.Should().Equal(manifest);
        source.Files.Keys.Should().BeEquivalentTo("routing.json", "a.json");
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("../outside.json")]
    [InlineData("sub/../../outside.json")]
    [InlineData("..\\outside.json")]
    [InlineData("/etc/passwd")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("C:win.ini")]
    [InlineData("")]
    public async Task ReadAsync_UnsafePathInManifest_ThrowsNamingThePath(string unsafePath)
    {
        Write("manifest.json", Manifest(unsafePath));
        Write("routing.json", "{}");

        var act = () => CreateReader().ReadAsync(CancellationToken.None);

        var failure = (await act.Should().ThrowAsync<InvalidDataException>()).Which;
        failure.Message.Should().Contain("manifest.json").And.Contain($"'{unsafePath}'");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ReadAsync_UnsafeRoutingPath_Throws()
    {
        Write("manifest.json", "{\"routing\":{\"path\":\"../routing.json\",\"sha256\":\"x\"},\"policies\":[]}");

        var act = () => CreateReader().ReadAsync(CancellationToken.None);

        (await act.Should().ThrowAsync<InvalidDataException>()).Which.Message.Should().Contain("'../routing.json'");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ReadAsync_UnsafePath_NeverReadsTheOutsideFile()
    {
        var outside = Path.Combine(Path.GetTempPath(), "tadss-outside-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(outside, "{}");
        try
        {
            Write("manifest.json", Manifest("../" + Path.GetFileName(outside)));
            Write("routing.json", "{}");

            var act = () => CreateReader().ReadAsync(CancellationToken.None);

            await act.Should().ThrowAsync<InvalidDataException>();
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ReadAsync_MissingManifest_ThrowsNamingTheFile()
    {
        var act = () => CreateReader().ReadAsync(CancellationToken.None);

        (await act.Should().ThrowAsync<FileNotFoundException>()).Which.Message.Should().Contain("manifest.json");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ReadAsync_MissingDirectory_Throws()
    {
        var act = () => CreateReader(Path.Combine(_directory, "nope")).ReadAsync(CancellationToken.None);

        await act.Should().ThrowAsync<FileNotFoundException>();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ReadAsync_MissingListedFile_ThrowsNamingTheFile()
    {
        Write("manifest.json", Manifest("a.json", "gone.json"));
        Write("routing.json", "{}");
        Write("a.json", "{}");

        var act = () => CreateReader().ReadAsync(CancellationToken.None);

        (await act.Should().ThrowAsync<FileNotFoundException>()).Which.Message.Should().Contain("gone.json");
    }

    /// <summary>Manifest không phải JSON: đọc không ném, trả manifest nguyên văn và không file nào để bộ dựng báo lỗi manifest với đủ đường dẫn.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ReadAsync_ManifestNotJson_ReturnsManifestWithNoFiles()
    {
        Write("manifest.json", "{ not json");
        Write("a.json", "{}");

        var source = await CreateReader().ReadAsync(CancellationToken.None);

        source.Files.Should().BeEmpty();
        Encoding.UTF8.GetString(source.ManifestBytes).Should().Be("{ not json");
    }

    /// <summary>Manifest là JSON nhưng gốc không phải object, hoặc mục không phải object có <c>path</c> chuỗi: bỏ qua mục đó, không ném, bộ dựng báo lỗi sau.</summary>
    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("[ { \"path\": \"a.json\" } ]", new string[0])]
    [InlineData("{ \"routing\": \"a.json\", \"policies\": { \"path\": \"a.json\" } }", new string[0])]
    [InlineData("{ \"policies\": [ \"b.json\", { \"path\": 5 }, { \"path\": \"a.json\" }, { \"path\": \"a.json\" } ] }", new[] { "a.json" })]
    public async Task ReadAsync_ManifestWithUnexpectedShape_ReadsOnlyWellFormedEntries(string manifest, string[] expectedFiles)
    {
        Write("manifest.json", manifest);
        Write("a.json", "{}");
        Write("b.json", "{}");

        var source = await CreateReader().ReadAsync(CancellationToken.None);

        source.Files.Keys.Should().BeEquivalentTo(expectedFiles);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ReadAsync_FileLockedBriefly_RetriesAndSucceeds()
    {
        Write("manifest.json", Manifest("a.json"));
        Write("routing.json", "{}");
        Write("a.json", "{ \"a\": 1 }");
        var locked = new FileStream(Path.Combine(_directory, "a.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        _ = Task.Run(async () =>
        {
            await Task.Delay(30);
            await locked.DisposeAsync();
        });

        var source = await CreateReader().ReadAsync(CancellationToken.None);

        Encoding.UTF8.GetString(source.Files["a.json"]).Should().Be("{ \"a\": 1 }");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ReadAsync_FileLockedThroughout_ThrowsIoExceptionNamingTheFile()
    {
        Write("manifest.json", Manifest("a.json"));
        Write("routing.json", "{}");
        Write("a.json", "{}");
        await using var locked = new FileStream(Path.Combine(_directory, "a.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        var act = () => CreateReader().ReadAsync(CancellationToken.None);

        (await act.Should().ThrowAsync<IOException>()).Which.Message.Should().Contain("a.json");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ReadAsync_CancelledToken_Propagates()
    {
        Write("manifest.json", Manifest("a.json"));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        var act = () => CreateReader().ReadAsync(cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task ReadAsync_RelativeDirectory_ResolvesAgainstContentRoot()
    {
        Write("manifest.json", Manifest("a.json"));
        Write("routing.json", "{}");
        Write("a.json", "{}");
        var parent = Path.GetDirectoryName(_directory) ?? throw new InvalidOperationException("Không có thư mục cha.");

        var source = await CreateReader(directory: Path.GetFileName(_directory), contentRoot: parent).ReadAsync(CancellationToken.None);

        source.Files.Keys.Should().BeEquivalentTo("routing.json", "a.json");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Resolve_RelativeAndAbsolute_AgainstContentRoot()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "content-root"));

        PolicyDirectoryResolver.Resolve("policies", root).Should().Be(Path.Combine(root, "policies"));
        PolicyDirectoryResolver.Resolve(_directory, root).Should().Be(Path.GetFullPath(_directory));
    }

    private sealed class FakeEnvironment : IHostEnvironment
    {
        public FakeEnvironment(string contentRoot)
        {
            ContentRootPath = contentRoot;
        }

        public string EnvironmentName { get; set; } = "Testing";

        public string ApplicationName { get; set; } = "Tests";

        public string ContentRootPath { get; set; }

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
