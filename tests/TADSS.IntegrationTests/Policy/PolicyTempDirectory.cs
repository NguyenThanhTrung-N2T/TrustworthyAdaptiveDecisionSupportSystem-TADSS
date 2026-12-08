using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TADSS.UnitTests.TestData;

namespace TADSS.IntegrationTests.Policy;

/// <summary>
/// Bản sao thư mục chính sách đi kèm image trong thư mục tạm cho test nạp nóng: sửa tỷ lệ cọc của hạng GOLD trong <c>smashcourt-default.json</c>,
/// viết lại <c>manifest.json</c> với mã băm đúng của các file hiện có, ghi file nguyên tử (file tạm rồi đổi tên đè) như công cụ triển khai.
/// </summary>
internal sealed class PolicyTempDirectory : IDisposable
{
    public const string DefaultFile = "smashcourt-default.json";

    private static readonly Regex GoldRate = new("""("name": "gold".*?"rate": )[0-9.]+""", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    private PolicyTempDirectory(string path)
    {
        Path = path;
        OriginalSetVersion = JsonNode.Parse(File.ReadAllText(System.IO.Path.Combine(path, "manifest.json")))?["setVersion"]?.GetValue<string>()
                             ?? throw new InvalidOperationException("Thiếu setVersion.");
    }

    /// <summary><c>setVersion</c> của bộ lúc mới chép (trước mọi lần sửa manifest).</summary>
    public string OriginalSetVersion { get; }

    /// <summary>Đường dẫn tuyệt đối của thư mục tạm.</summary>
    public string Path { get; }

    /// <summary>Sao chép các file <c>*.json</c> của bộ đi kèm image sang một thư mục tạm mới.</summary>
    public static PolicyTempDirectory CopyShipped()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tadss-policies-it-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        foreach (var file in Directory.EnumerateFiles(RepositoryPaths.Resolve("src", "TADSS.Runtime.Api", "policies"), "*.json"))
        {
            File.Copy(file, System.IO.Path.Combine(path, System.IO.Path.GetFileName(file)));
        }

        return new PolicyTempDirectory(path);
    }

    /// <summary>Đọc một file của thư mục.</summary>
    public string Read(string name) => File.ReadAllText(System.IO.Path.Combine(Path, name), Encoding.UTF8);

    /// <summary>Ghi nguyên tử (file tạm rồi đổi tên đè), UTF-8 không BOM.</summary>
    public void Write(string name, string content)
    {
        var target = System.IO.Path.Combine(Path, name);
        var temp = target + ".tmp";
        File.WriteAllBytes(temp, new UTF8Encoding(false).GetBytes(content));
        File.Move(temp, target, overwrite: true);
    }

    /// <summary>Ghi lại <c>smashcourt-default.json</c> với tỷ lệ cọc hạng GOLD mới (chưa đụng manifest).</summary>
    public void WriteGoldRate(string rate) => Write(DefaultFile, GoldRate.Replace(Read(DefaultFile), "${1}" + rate));

    /// <summary>Viết lại <c>manifest.json</c>: đặt <c>setVersion</c> mới và mã băm của mọi file nó liệt kê bằng đúng nội dung đang có trên đĩa.</summary>
    public void WriteManifest(string setVersion)
    {
        var manifest = JsonNode.Parse(Read("manifest.json")) ?? throw new InvalidOperationException("Manifest rỗng.");
        manifest["setVersion"] = setVersion;
        Rehash(manifest["routing"]);
        foreach (var entry in manifest["policies"]?.AsArray() ?? [])
        {
            Rehash(entry);
        }

        Write("manifest.json", manifest.ToJsonString());
    }

    /// <summary>Giá trị <c>setVersion</c> hiện có trong manifest.</summary>
    public string SetVersion() => JsonNode.Parse(Read("manifest.json"))?["setVersion"]?.GetValue<string>() ?? throw new InvalidOperationException("Thiếu setVersion.");

    /// <inheritdoc />
    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }

    private void Rehash(JsonNode? entry)
    {
        var file = entry?["path"]?.GetValue<string>() ?? throw new InvalidOperationException("Thiếu path.");
        var bytes = File.ReadAllBytes(System.IO.Path.Combine(Path, file));
        entry["sha256"] = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }
}
