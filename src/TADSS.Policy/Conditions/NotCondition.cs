namespace TADSS.Policy.Conditions;

/// <summary>Phủ định một điều kiện.</summary>
/// <param name="Inner">Điều kiện bị phủ định.</param>
public sealed record NotCondition(Condition Inner) : Condition;
