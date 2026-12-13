namespace TADSS.Strategies.RiskAdjusted;

/// <summary>
/// Một ô của bảng rủi ro (bind từ <c>Tables:{Id}:Root</c> hoặc <c>Tables:{Id}:LeadTimeCells:{Ô}</c>): số đơn đã kết thúc
/// <see cref="N"/> và số đơn có thiệt hại <see cref="K"/> của ô, đếm offline trên dữ liệu học rồi đóng băng trong cấu hình.
/// </summary>
public sealed class RiskCellOptions
{
    /// <summary>Số đơn đã kết thúc của ô (≥ 0; ô gốc phải &gt; 0).</summary>
    public int N { get; init; }

    /// <summary>Số đơn có thiệt hại của ô (0 ≤ <see cref="K"/> ≤ <see cref="N"/>).</summary>
    public int K { get; init; }
}
