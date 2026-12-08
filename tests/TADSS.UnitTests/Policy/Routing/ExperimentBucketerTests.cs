using FluentAssertions;
using TADSS.Policy.Routing;
using Xunit;

namespace TADSS.UnitTests.Policy.Routing;

/// <summary>UT-16: ô chia nhánh thí nghiệm (K8) tất định, gần đều, mở rộng nhánh không đẩy đơn ra, đổi muối là chia lại.</summary>
public class ExperimentBucketerTests
{
    private static readonly byte[] Secret = "test-secret"u8.ToArray();

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("customer-1", 1928)]
    [InlineData("4f1c2a9e-0000-4000-8000-000000000001", 2104)]
    public void Bucket_MatchesReferenceHmacSha256(string unitKey, int expected)
    {
        // Giá trị tham chiếu tính độc lập bằng Python: hmac.new(secret, "exp-1|salt-a|<unit>", sha256), 8 byte đầu big-endian mod 10000.
        ExperimentBucketer.Bucket(Secret, "exp-1", "salt-a", unitKey).Should().Be(expected);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Bucket_IsDeterministic_AndInRange()
    {
        var keys = Keys(1_000).ToArray();

        var first = keys.Select(key => ExperimentBucketer.Bucket(Secret, "exp-1", "salt-a", key)).ToArray();
        var second = keys.Select(key => ExperimentBucketer.Bucket(Secret, "exp-1", "salt-a", key)).ToArray();

        second.Should().Equal(first);
        first.Should().OnlyContain(bucket => bucket >= 0 && bucket < ExperimentBucketer.BucketCount);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Bucket_IsNearlyUniform_EachTenthWithinOnePoint()
    {
        const int total = 100_000;

        var tenths = Keys(total)
            .Select(key => ExperimentBucketer.Bucket(Secret, "exp-1", "salt-a", key) / 1_000)
            .GroupBy(tenth => tenth)
            .ToDictionary(group => group.Key, group => group.Count());

        tenths.Keys.Should().BeEquivalentTo(Enumerable.Range(0, 10));
        tenths.Values.Should().OnlyContain(count => count >= 9_000 && count <= 11_000, "mỗi phần mười phải trong 10 % ± 1 %");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void IncreasingActive_KeepsEveryUnitAlreadyInArm()
    {
        var arm1000 = new ExperimentArm("candidate", "x", 0, 5_000, 1_000);
        var arm2000 = arm1000 with { Active = 2_000 };

        var buckets = Keys(10_000).Select(key => ExperimentBucketer.Bucket(Secret, "exp-1", "salt-a", key)).ToArray();

        var before = buckets.Where(bucket => InArm(arm1000, bucket)).ToArray();
        before.Should().NotBeEmpty();
        before.Where(bucket => !InArm(arm2000, bucket)).Should().BeEmpty();
        buckets.Count(bucket => InArm(arm2000, bucket)).Should().BeGreaterThan(before.Length);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void ChangingSalt_Reshuffles()
    {
        var keys = Keys(10_000).ToArray();

        var unchanged = keys.Count(key =>
            ExperimentBucketer.Bucket(Secret, "exp-1", "salt-a", key) == ExperimentBucketer.Bucket(Secret, "exp-1", "salt-b", key));

        unchanged.Should().BeLessThan(50, "đổi muối phải xáo lại gần như mọi ô (trùng ngẫu nhiên khoảng 1/10000)");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void EmptySecret_Throws()
    {
        FluentActions.Invoking(() => ExperimentBucketer.Bucket([], "exp-1", "salt-a", "k")).Should().Throw<ArgumentException>();
    }

    private static bool InArm(ExperimentArm arm, int bucket) => bucket >= arm.RangeStart && bucket < arm.RangeStart + arm.Active;

    private static IEnumerable<string> Keys(int count)
    {
        var random = new Random(20261207);
        var buffer = new byte[16];
        for (var i = 0; i < count; i++)
        {
            random.NextBytes(buffer);
            yield return new Guid(buffer).ToString();
        }
    }
}
