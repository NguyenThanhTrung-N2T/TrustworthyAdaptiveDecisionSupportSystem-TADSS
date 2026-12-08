using Xunit;

namespace TADSS.UnitTests.TestData;

/// <summary>
/// <see cref="FactAttribute"/> tự bỏ qua (kèm lý do) khi thiếu file dữ liệu riêng trong <c>data/private/</c> (gitignore, không có trên CI).
/// </summary>
internal sealed class PrivateDataFactAttribute : FactAttribute
{
    /// <summary>Bỏ qua khi file <c>data/private/&lt;fileName&gt;</c> không tồn tại.</summary>
    public PrivateDataFactAttribute(string fileName)
    {
        if (!File.Exists(RepositoryPaths.Resolve("data", "private", fileName)))
        {
            Skip = $"Thiếu data/private/{fileName} (dữ liệu riêng, không có trên CI).";
        }
    }
}
