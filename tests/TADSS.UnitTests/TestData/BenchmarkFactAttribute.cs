using Xunit;

namespace TADSS.UnitTests.TestData;

/// <summary>
/// <see cref="FactAttribute"/> chỉ chạy khi đặt biến môi trường <c>TADSS_RUN_BENCH=1</c>; không thì bỏ qua kèm lý do
/// (bài đo tốn thời gian và chỉ có nghĩa khi máy rảnh, không chạy trong bộ unit test thường).
/// </summary>
internal sealed class BenchmarkFactAttribute : FactAttribute
{
    /// <summary>Tên biến môi trường bật bài đo.</summary>
    public const string EnvironmentVariable = "TADSS_RUN_BENCH";

    /// <summary>Bỏ qua khi <c>TADSS_RUN_BENCH</c> khác <c>1</c>.</summary>
    public BenchmarkFactAttribute()
    {
        if (Environment.GetEnvironmentVariable(EnvironmentVariable) != "1")
        {
            Skip = $"Bài đo hiệu năng chỉ chạy khi đặt {EnvironmentVariable}=1 (máy rảnh, bản Release).";
        }
    }
}
