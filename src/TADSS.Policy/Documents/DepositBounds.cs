namespace TADSS.Policy.Documents;

/// <summary>Giới hạn của tỷ lệ cọc sau mọi điều chỉnh: làm tròn lên theo bước rồi chặn trong [sàn, trần].</summary>
/// <param name="Floor">Sàn, trong [0, 1].</param>
/// <param name="Ceiling">Trần tuyệt đối, trong [sàn, 1].</param>
/// <param name="Step">Bước làm tròn lên (lớn hơn 0), null khi không làm tròn.</param>
public sealed record DepositBounds(decimal Floor, decimal Ceiling, decimal? Step);
