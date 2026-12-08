using FluentAssertions;
using Shared.DecisionContractSDK.Decisions;
using TADSS.Application.Routing;
using TADSS.Policy.Facts;
using TADSS.Policy.Routing;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Application.Routing;

/// <summary>
/// UT-16 (K8): thí nghiệm thắng luật khi cùng khớp, tăng <c>Active</c> không đẩy đơn ra khỏi nhánh, khách vãng lai chia theo mã đơn,
/// bảng không đổi khi người gọi sửa bí mật sau <see cref="PolicyRoutingTable.Compile"/>, và khóa metadata luôn so khớp phân biệt hoa thường.
/// </summary>
public class PolicyRoutingTableExperimentTests
{
    private static readonly byte[] Secret = "routing-test-secret"u8.ToArray();
    private static readonly DecisionContext Context = DomainTestData.CreateContext();

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_RuleAndArmBothMatch_ExperimentWinsOverRule()
    {
        var table = Compile(SingleArmDocument(active: 10_000));

        var route = table.Route(DomainTestData.CreateReservation(), Context);

        route.Strategy.Strategy.StrategyName.Should().Be("arm-a");
        route.ExperimentId.Should().Be("exp-1");
        route.Arm.Should().Be("all");
        route.RuleName.Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_RuleAndArmBothMatchButArmInactive_RuleIsUsed()
    {
        var table = Compile(SingleArmDocument(active: 0));

        var route = table.Route(DomainTestData.CreateReservation(), Context);

        route.RuleName.Should().Be("vnd");
        route.Strategy.Strategy.StrategyName.Should().Be("rule-a");
        route.ExperimentId.Should().BeNull();
        route.Arm.Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_RaisingActive_KeepsEveryEarlierArmMember()
    {
        var small = Compile(GrowthDocument(active: 1_000));
        var large = Compile(GrowthDocument(active: 3_000));
        var reservations = Enumerable.Range(0, 3_000)
            .Select(_ => DomainTestData.CreateReservation(customer: DomainTestData.CreateMember()))
            .ToArray();

        var inSmall = reservations.Where(r => small.Route(r, Context).Arm == "grow").ToArray();
        var inLarge = reservations.Where(r => large.Route(r, Context).Arm == "grow").ToArray();

        inSmall.Should().NotBeEmpty();
        inSmall.Should().OnlyContain(r => large.Route(r, Context).Arm == "grow", "tăng Active chỉ thêm đơn vào nhánh");
        inLarge.Length.Should().BeGreaterThan(inSmall.Length);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_UnitCustomerWithoutCustomerId_UsesReservationIdAsKey()
    {
        var table = Compile(PolicyRoutingTableData.Document(experiment: PolicyRoutingTableData.Experiment(
            "customer", arms: [PolicyRoutingTableData.Arm("low", "arm-a", 0, 5_000, 5_000), PolicyRoutingTableData.Arm("high", "arm-b", 5_000, 10_000, 5_000)])));

        foreach (var _ in Enumerable.Range(0, 100))
        {
            var reservationId = Guid.NewGuid();
            var guest = DomainTestData.CreateReservation(customer: DomainTestData.CreateGuest(), reservationId: reservationId);
            var expectedBucket = ExperimentBucketer.Bucket(Secret, "exp-1", "salt-1", reservationId.ToString("D"));

            table.Route(guest, Context).Arm.Should().Be(expectedBucket < 5_000 ? "low" : "high");
        }
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_SecretMutatedAfterCompile_DoesNotChangeBuckets()
    {
        var secret = (byte[])Secret.Clone();
        var document = GrowthDocument(active: 5_000);
        var table = PolicyRoutingTable.Compile(document, PolicyRoutingTableData.Strategies, new Dictionary<string, FieldType>(), secret);
        var reservations = Enumerable.Range(0, 200).Select(_ => DomainTestData.CreateReservation(customer: DomainTestData.CreateMember())).ToArray();
        var before = reservations.Select(r => table.Route(r, Context).Arm).ToArray();

        Array.Clear(secret);

        reservations.Select(r => table.Route(r, Context).Arm).Should().Equal(before);
    }

    /// <summary>
    /// Chốt chặn đầu-cuối: dù người gọi đưa từ điển khóa metadata không phân biệt hoa thường, định tuyến vẫn phân biệt hoa thường vì
    /// <c>PolicyFacts</c> luôn dựng trường bằng so sánh theo thứ tự ký tự. Test này KHÔNG chốt bộ so sánh của bản sao khóa (bản sao chỉ
    /// được duyệt, nên bộ so sánh của nó không ảnh hưởng kết quả; đã chứng minh bằng đột biến ở báo cáo Task 9, vòng sửa 3).
    /// </summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Route_CallerSuppliesCaseInsensitiveMetadataKeys_RoutingStaysCaseSensitive()
    {
        var parseKeys = new Dictionary<string, FieldType> { ["Segment"] = FieldType.Text };
        var document = PolicyRoutingTableData.Document(
            rules: [PolicyRoutingTableData.Rule("vip", "metadata.Segment", "==", "\"vip\"", "rule-a")],
            metadataKeys: parseKeys);
        var table = PolicyRoutingTable.Compile(
            document,
            PolicyRoutingTableData.Strategies,
            new Dictionary<string, FieldType>(StringComparer.OrdinalIgnoreCase) { ["Segment"] = FieldType.Text },
            Secret);

        var exact = table.Route(DomainTestData.CreateReservation(metadata: new Dictionary<string, string> { ["Segment"] = "vip" }), Context);
        var otherCase = table.Route(DomainTestData.CreateReservation(metadata: new Dictionary<string, string> { ["segment"] = "vip" }), Context);

        exact.RuleName.Should().Be("vip");
        otherCase.RuleName.Should().BeNull("khóa metadata của reservation so khớp phân biệt hoa thường");
    }

    private static RoutingDocument SingleArmDocument(int active) =>
        PolicyRoutingTableData.Document(
            rules: [PolicyRoutingTableData.Rule("vnd", "currency", "==", "\"VND\"", "rule-a")],
            experiment: PolicyRoutingTableData.Experiment("customer", arms: [PolicyRoutingTableData.Arm("all", "arm-a", 0, 10_000, active)]));

    private static RoutingDocument GrowthDocument(int active) =>
        PolicyRoutingTableData.Document(experiment: PolicyRoutingTableData.Experiment(
            "customer", arms: [PolicyRoutingTableData.Arm("grow", "arm-a", 0, 5_000, active)]));

    private static PolicyRoutingTable Compile(RoutingDocument document) =>
        PolicyRoutingTable.Compile(document, PolicyRoutingTableData.Strategies, new Dictionary<string, FieldType>(), Secret);
}
