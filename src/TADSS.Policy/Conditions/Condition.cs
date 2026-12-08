namespace TADSS.Policy.Conditions;

/// <summary>
/// Nút của cây điều kiện trong file chính sách: tổ hợp <see cref="AllCondition"/>, <see cref="AnyCondition"/>, <see cref="NotCondition"/>
/// hoặc lá <see cref="CompareCondition"/>. Cây đã qua bộ kiểm kiểu trước khi đánh giá.
/// </summary>
public abstract record Condition;
