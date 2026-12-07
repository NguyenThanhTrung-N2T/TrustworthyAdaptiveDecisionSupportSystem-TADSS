namespace TADSS.Policy.Routing;

/// <summary>
/// Một nhánh của thí nghiệm: sở hữu đoạn ô cố định <c>[RangeStart, RangeEnd)</c> trong 0…9999; đơn thuộc nhánh khi
/// <c>RangeStart ≤ ô &lt; RangeStart + Active</c>. Tăng <see cref="Active"/> chỉ thêm đơn vào nhánh, không đẩy đơn đã thuộc nhánh ra.
/// </summary>
/// <param name="Name">Tên nhánh (ghi vào cột <c>arm</c>).</param>
/// <param name="Strategy">Strategy hoặc chính sách của nhánh.</param>
/// <param name="RangeStart">Ô đầu của đoạn sở hữu.</param>
/// <param name="RangeEnd">Ô cuối (không gồm) của đoạn sở hữu.</param>
/// <param name="Active">Số ô đang bật tính từ <paramref name="RangeStart"/>.</param>
public sealed record ExperimentArm(string Name, string Strategy, int RangeStart, int RangeEnd, int Active);
