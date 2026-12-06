using TADSS.Policy.Facts;

namespace TADSS.Policy.Conditions;

/// <summary>Đánh giá điều kiện trên các trường đã tính sẵn của một request; hàm thuần, không ném với dữ liệu đã qua bộ kiểm.</summary>
public static class ConditionEvaluator
{
    /// <summary>Trả kết quả của điều kiện.</summary>
    /// <param name="condition">Điều kiện đã qua kiểm kiểu.</param>
    /// <param name="facts">Các trường của request.</param>
    /// <exception cref="ArgumentOutOfRangeException">Khi gặp loại nút điều kiện không hỗ trợ.</exception>
    public static bool Evaluate(Condition condition, PolicyFacts facts)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(facts);

        return condition switch
        {
            AllCondition all => all.Items.All(item => Evaluate(item, facts)),
            AnyCondition any => any.Items.Any(item => Evaluate(item, facts)),
            NotCondition not => !Evaluate(not.Inner, facts),
            CompareCondition compare => Compare(compare, facts),
            _ => throw new ArgumentOutOfRangeException(nameof(condition), condition.GetType().Name, "Loại điều kiện không hỗ trợ.")
        };
    }

    private static bool Compare(CompareCondition condition, PolicyFacts facts)
    {
        var left = facts.Get(condition.Field);
        if (condition.Op == CompareOperator.Exists)
        {
            return !left.IsNull;
        }

        if (left.IsNull)
        {
            return false;
        }

        if (condition.RefField is not null)
        {
            var right = facts.Get(condition.RefField);
            return !right.IsNull && Ordered(left, right, condition.Op);
        }

        return condition.Op switch
        {
            CompareOperator.In => condition.Values.Any(value => value.Equals(left)),
            CompareOperator.NotIn => condition.Values.All(value => !value.Equals(left)),
            CompareOperator.Between => left.Number >= condition.Values[0].Number && left.Number <= condition.Values[1].Number,
            _ => Ordered(left, condition.Values[0], condition.Op)
        };
    }

    private static bool Ordered(FieldValue left, FieldValue right, CompareOperator op)
    {
        if (left.Type == FieldType.Number)
        {
            return op switch
            {
                CompareOperator.Eq => left.Number == right.Number,
                CompareOperator.Ne => left.Number != right.Number,
                CompareOperator.Lt => left.Number < right.Number,
                CompareOperator.Le => left.Number <= right.Number,
                CompareOperator.Gt => left.Number > right.Number,
                CompareOperator.Ge => left.Number >= right.Number,
                _ => false
            };
        }

        // Bool / Text: bộ kiểm chỉ cho phép bằng / khác.
        return op switch
        {
            CompareOperator.Eq => left.Equals(right),
            CompareOperator.Ne => !left.Equals(right),
            _ => false
        };
    }
}
