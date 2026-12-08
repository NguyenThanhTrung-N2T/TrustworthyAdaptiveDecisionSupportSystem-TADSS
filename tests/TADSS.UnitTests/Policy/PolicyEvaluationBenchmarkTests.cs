using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using FluentAssertions;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Interfaces;
using TADSS.Policy;
using TADSS.Policy.Facts;
using TADSS.Strategies.Default;
using TADSS.UnitTests.Policy.Equivalence;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Policy;

/// <summary>
/// O6 (mã danh mục UT-16, bộ máy chính sách): thời gian một lần <c>EvaluateAsync</c> của <see cref="PolicyDecisionStrategy"/> (file đi kèm image,
/// đã đọc và biên dịch trước khi bấm giờ) so với <see cref="DefaultDecisionStrategy"/> (cấu hình deploy) trong cùng tiến trình, cùng dữ liệu.
/// Chỉ chạy khi <c>TADSS_RUN_BENCH=1</c>. Thiết kế: khởi động 20.000 lần mỗi bên; 5 lượt, mỗi lượt đo 200.000 quyết định mỗi bên, bên đo trước đổi
/// theo thứ tự A B B A A (A = C#, B = chính sách; vòng 1: A rồi B, vòng 2-3: B rồi A, vòng 4-5: A rồi B) để trôi xung nhịp / nhiệt không dồn vào một bên.
/// Dữ liệu là toàn lưới đại diện (gồm ô khách không gửi lịch sử) lặp vòng, nên không bên nào chạy trên đường đi trùng lặp. Kết quả ghi ra
/// <c>TestResults/policy-bench.json</c>; thất bại khi trung vị chênh lệch p95 giữa các lượt (chính sách − C#) vượt 5 ms.
/// </summary>
public class PolicyEvaluationBenchmarkTests
{
    private const int WarmupPerSide = 20_000;
    private const int Rounds = 5;
    private const int DecisionsPerRound = 200_000;
    private const double MaxP95DeltaMicroseconds = 5_000;

    /// <summary>Bên đo trước ở từng lượt: <c>true</c> = C# (A) trước, <c>false</c> = chính sách (B) trước, theo thứ tự A B B A A.</summary>
    private static readonly bool[] CSharpFirst = [true, false, false, true, true];

    private static readonly IReadOnlyDictionary<string, FieldType> NoMetadata = new Dictionary<string, FieldType>();

    [BenchmarkFact]
    [Trait("Category", "Benchmark")]
    [Trait("CatalogId", "UT-16")]
    public async Task EvaluateAsync_ShippedPolicyVersusCSharp_MedianP95DeltaWithinFiveMilliseconds()
    {
        var deploy = DefaultPolicyGrid.OptionsFor("deploy");
        var policy = DefaultPolicyEquivalenceTests.Parse(File.ReadAllText(RepositoryPaths.PolicyFile("smashcourt-default.json")));
        var csharp = new DefaultDecisionStrategy(deploy);
        var engine = new PolicyDecisionStrategy(policy, NoMetadata);
        var reservations = DefaultPolicyGrid.All(includeMissingHistory: true).ToArray();
        var context = DomainTestData.CreateContext();

        var warmupSink = await WarmUpAsync(csharp, engine, reservations, context);
        var csharpRounds = new List<LatencyPercentiles>();
        var policyRounds = new List<LatencyPercentiles>();
        var csharpTicks = new long[DecisionsPerRound];
        var policyTicks = new long[DecisionsPerRound];
        var sink = warmupSink;

        for (var round = 0; round < Rounds; round++)
        {
            if (CSharpFirst[round])
            {
                (var first, sink) = await MeasureAsync(csharp, reservations, context, csharpTicks, sink);
                csharpRounds.Add(first);
                (var second, sink) = await MeasureAsync(engine, reservations, context, policyTicks, sink);
                policyRounds.Add(second);
            }
            else
            {
                (var first, sink) = await MeasureAsync(engine, reservations, context, policyTicks, sink);
                policyRounds.Add(first);
                (var second, sink) = await MeasureAsync(csharp, reservations, context, csharpTicks, sink);
                csharpRounds.Add(second);
            }
        }

        var deltas = policyRounds.Zip(csharpRounds, (policyRound, csharpRound) => policyRound.P95Microseconds - csharpRound.P95Microseconds).ToArray();
        var medianDelta = Median(deltas);
        WriteReport(csharpRounds, policyRounds, deltas, medianDelta, reservations.Length, sink);

        medianDelta.Should().BeLessThanOrEqualTo(MaxP95DeltaMicroseconds,
            "O6: trung vị chênh lệch p95 (chính sách − C#) qua {0} lượt phải ≤ 5 ms (đo được {1:F2} µs)", Rounds, medianDelta);
    }

    private static async Task<decimal> WarmUpAsync(
        IReservationDecisionStrategy a, IReservationDecisionStrategy b, Reservation[] reservations, DecisionContext context)
    {
        var sink = 0m;
        for (var i = 0; i < WarmupPerSide; i++)
        {
            var reservation = reservations[i % reservations.Length];
            sink += (await a.EvaluateAsync(reservation, context, CancellationToken.None)).DepositRate ?? 0m;
            sink += (await b.EvaluateAsync(reservation, context, CancellationToken.None)).DepositRate ?? 0m;
        }

        return sink;
    }

    /// <summary>Đo <see cref="DecisionsPerRound"/> lần, mỗi lần một ô lưới kế tiếp (lặp vòng); mảng tick cấp sẵn, tính phân vị sau khi đo xong.</summary>
    private static async Task<(LatencyPercentiles Percentiles, decimal Sink)> MeasureAsync(
        IReservationDecisionStrategy strategy, Reservation[] reservations, DecisionContext context, long[] ticks, decimal sink)
    {
        for (var i = 0; i < ticks.Length; i++)
        {
            var reservation = reservations[i % reservations.Length];
            var started = Stopwatch.GetTimestamp();
            var decision = await strategy.EvaluateAsync(reservation, context, CancellationToken.None);
            ticks[i] = Stopwatch.GetTimestamp() - started;
            sink += decision.DepositRate ?? 0m;
        }

        return (LatencyPercentiles.From(ticks), sink);
    }

    private static double Median(double[] values)
    {
        var sorted = values.Order().ToArray();
        return sorted[sorted.Length / 2];
    }

    private static void WriteReport(
        List<LatencyPercentiles> csharpRounds, List<LatencyPercentiles> policyRounds, double[] deltas, double medianDelta, int gridSize, decimal sink)
    {
        var report = new
        {
            code = "UT-16",
            criterion = "O6",
            machineName = Environment.MachineName,
            processorCount = Environment.ProcessorCount,
            dotnet = Environment.Version.ToString(),
            dateUtc = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            warmupPerSide = WarmupPerSide,
            rounds = Rounds,
            decisionsPerRoundPerSide = DecisionsPerRound,
            gridSize,
            interleave = "A B B A A (A = DefaultDecisionStrategy C#, B = PolicyDecisionStrategy; bên đo trước của lượt 1..5)",
            unit = "microsecond",
            csharp = csharpRounds,
            policy = policyRounds,
            p95DeltaPerRoundMicroseconds = deltas,
            medianP95DeltaMicroseconds = medianDelta,
            thresholdMicroseconds = MaxP95DeltaMicroseconds,
            sink,
        };
        var path = RepositoryPaths.Resolve("TestResults", "policy-bench.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        File.WriteAllText(path, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>p50 / p95 / p99 của một lượt đo, đã đổi từ tick Stopwatch sang micro giây.</summary>
    private sealed record LatencyPercentiles(double P50Microseconds, double P95Microseconds, double P99Microseconds)
    {
        public static LatencyPercentiles From(long[] ticks)
        {
            Array.Sort(ticks);
            return new LatencyPercentiles(At(ticks, 0.50), At(ticks, 0.95), At(ticks, 0.99));
        }

        private static double At(long[] sorted, double quantile)
        {
            var index = (int)Math.Ceiling(quantile * sorted.Length) - 1;
            return sorted[Math.Clamp(index, 0, sorted.Length - 1)] * 1_000_000.0 / Stopwatch.Frequency;
        }
    }
}
