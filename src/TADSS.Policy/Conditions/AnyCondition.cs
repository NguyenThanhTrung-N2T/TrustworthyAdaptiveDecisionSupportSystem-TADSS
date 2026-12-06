namespace TADSS.Policy.Conditions;

/// <summary>Đúng khi có ít nhất một điều kiện con đúng (danh sách rỗng bị bộ kiểm từ chối).</summary>
/// <param name="Items">Các điều kiện con.</param>
public sealed record AnyCondition(IReadOnlyList<Condition> Items) : Condition;
