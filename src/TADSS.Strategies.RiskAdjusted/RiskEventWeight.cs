using System.Globalization;
using System.Numerics;

namespace TADSS.Strategies.RiskAdjusted;

/// <summary>
/// Trọng số suy giảm theo thời gian của một sự kiện thiệt hại (contract v3, P6-86): <c>0,5^(tuổi / HalfLifeDays)</c>, làm tròn nửa lên
/// <see cref="Decimals"/> chữ số. <see cref="decimal"/> không có lũy thừa phân số nên tính bằng số nguyên không âm (<see cref="BigInteger"/>,
/// chia cắt = chia sàn) theo đúng từng bước của <c>tools/evidence/risk_table.py::event_weight</c>, để công cụ đánh giá và strategy cho cùng
/// giá trị tới từng chữ số: <c>q, r = divmod(tuổi, HalfLifeDays·TicksPerDay)</c>; <c>y = r·ln2 / mẫu</c> ở dấu chấm cố định 10^40;
/// <c>e^y</c> theo chuỗi Taylor (số hạng <c>t·y / (10^40·i)</c> tới khi bằng 0); <c>2^-(r/mẫu) = 10^80 / e^y</c>; chia sàn cho <c>2^q</c>;
/// làm tròn về 12 chữ số. Tuổi 0 ⇒ 1, đúng một nửa đời ⇒ 0,5, từ 64 nửa đời ⇒ 0. Hàm thuần, thread-safe.
/// </summary>
public static class RiskEventWeight
{
    /// <summary>Số chữ số thập phân của trọng số.</summary>
    public const int Decimals = 12;

    private const int MaxHalvings = 64;

    private static readonly BigInteger Fixed = BigInteger.Pow(10, 40);

    // Sàn của ln 2 · 10^40
    private static readonly BigInteger Ln2Fixed = BigInteger.Parse("6931471805599453094172321214581765680755", CultureInfo.InvariantCulture);

    private static readonly BigInteger WeightScale = BigInteger.Pow(10, Decimals);

    private static readonly decimal WeightUnit = 0.000000000001m;

    /// <summary>Trọng số của sự kiện có tuổi <paramref name="ageTicks"/> (tick 100 ns, ≥ 0) với nửa đời <paramref name="halfLifeDays"/> ngày (&gt; 0).</summary>
    /// <param name="ageTicks">Tuổi của sự kiện: <c>requestedAt − occurredAt</c> tính bằng tick.</param>
    /// <param name="halfLifeDays">Nửa đời (ngày).</param>
    /// <exception cref="ArgumentOutOfRangeException">Khi tuổi âm hoặc nửa đời ≤ 0.</exception>
    public static decimal Of(long ageTicks, int halfLifeDays)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ageTicks);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(halfLifeDays);

        var period = new BigInteger(halfLifeDays) * TimeSpan.TicksPerDay;
        var halvings = BigInteger.DivRem(ageTicks, period, out var rest);
        if (halvings >= MaxHalvings)
        {
            return 0m;
        }

        var y = rest * Ln2Fixed / period;
        var total = Fixed;
        var term = Fixed;
        for (var index = 1; ; index++)
        {
            term = term * y / (Fixed * index);
            if (term.IsZero)
            {
                break;
            }

            total += term;
        }

        var value = (Fixed * Fixed / total) >> (int)halvings;
        var scaled = (value * WeightScale + Fixed / 2) / Fixed;
        return (decimal)(long)scaled * WeightUnit;
    }
}
