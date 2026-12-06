namespace TADSS.Policy.Conditions;

/// <summary>Đúng khi mọi điều kiện con đúng (danh sách rỗng bị bộ kiểm từ chối).</summary>
/// <param name="Items">Các điều kiện con.</param>
public sealed record AllCondition(IReadOnlyList<Condition> Items) : Condition;
