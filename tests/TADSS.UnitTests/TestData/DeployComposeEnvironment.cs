namespace TADSS.UnitTests.TestData;

/// <summary>
/// Biến môi trường <c>Tadss__Routing__*</c>, <c>Tadss__Shadow__*</c>, <c>Tadss__Strategies__*</c> của service <c>tadss</c> trong compose deploy
/// (<c>SmashCourt-BE/deploy/docker-compose.yml</c>, repo BE nằm cạnh repo này trong workspace), đổi <c>__</c> thành <c>:</c> để chồng lên
/// <c>appsettings.json</c> như provider biến môi trường. Chỉ đọc ba nhóm khóa đó (không đọc khóa bí mật, giá trị <c>${...}</c> không bao giờ được nạp).
/// CI của TADSS chỉ checkout repo này nên file có thể không có: <see cref="TryRead"/> trả <c>null</c>.
/// </summary>
internal static class DeployComposeEnvironment
{
    private static readonly string[] Prefixes = ["Tadss__Routing__", "Tadss__Shadow__", "Tadss__Strategies__"];

    /// <summary>Đường dẫn file compose deploy (đi tương đối từ thư mục gốc repo TADSS).</summary>
    public static string ComposePath => RepositoryPaths.Resolve("..", "SmashCourt-BE", "deploy", "docker-compose.yml");

    /// <summary>Các cặp khóa cấu hình của service <c>tadss</c>, hoặc <c>null</c> khi workspace không có repo BE.</summary>
    public static IReadOnlyList<(string Key, string Value)>? TryRead() =>
        File.Exists(ComposePath) ? Parse(File.ReadAllLines(ComposePath)) : null;

    /// <summary>Tách khối <c>environment</c> của service <c>tadss</c> (thụt 2 dấu cách) từ nội dung compose dạng <c>Khóa: giá trị</c>.</summary>
    public static IReadOnlyList<(string Key, string Value)> Parse(IEnumerable<string> lines)
    {
        var pairs = new List<(string Key, string Value)>();
        var inServices = false;
        var inService = false;
        foreach (var line in lines)
        {
            // Khóa cấp cao nhất: chỉ khối services: chứa service (volumes:, networks: cũng có khóa thụt hai dấu cách)
            if (line.Length > 0 && line[0] != ' ' && line[0] != '#')
            {
                inServices = line.TrimEnd() == "services:";
                inService = false;
                continue;
            }

            // Tên service: đúng hai dấu cách thụt đầu dòng trong services:
            if (line.Length > 2 && line.StartsWith("  ", StringComparison.Ordinal) && line[2] != ' ' && line[2] != '#')
            {
                inService = inServices && line.Trim() == "tadss:";
                continue;
            }

            if (!inService)
            {
                continue;
            }

            var trimmed = line.Trim();
            if (!Prefixes.Any(prefix => trimmed.StartsWith(prefix, StringComparison.Ordinal)))
            {
                continue;
            }

            var separator = trimmed.IndexOf(':', StringComparison.Ordinal);
            var value = trimmed[(separator + 1)..];
            var comment = value.IndexOf(" #", StringComparison.Ordinal);
            value = (comment >= 0 ? value[..comment] : value).Trim().Trim('"');
            if (value.StartsWith("${", StringComparison.Ordinal))
            {
                continue;
            }

            pairs.Add((trimmed[..separator].Replace("__", ":", StringComparison.Ordinal), value));
        }

        return pairs;
    }
}
