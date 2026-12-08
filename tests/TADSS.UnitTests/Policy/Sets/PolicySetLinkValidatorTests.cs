using System.Text.Json.Nodes;
using FluentAssertions;
using TADSS.Policy.Sets;
using TADSS.Policy.Validation;
using TADSS.UnitTests.TestData;
using Xunit;

namespace TADSS.UnitTests.Policy.Sets;

/// <summary>
/// UT-16: phần định danh của thí nghiệm mà bộ kiểm liên kết (<c>PolicySetLinkValidator</c>, gọi qua <see cref="PolicySetBuilder"/>) bắt:
/// mã thí nghiệm, muối, tên nhánh sai dạng hoặc trùng. Các lỗi đoạn ô, active, thiếu bí mật nằm ở <see cref="PolicySetBuilderTests"/>.
/// </summary>
public class PolicySetLinkValidatorTests
{
    private static PolicySource Source(string id = "deposit-ab", string salt = "s1", string firstArm = "control", string secondArm = "candidate")
    {
        var routing = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["default"] = "test-policy",
            ["experiment"] = new JsonObject
            {
                ["id"] = id, ["salt"] = salt, ["hashVersion"] = "HMAC-SHA256-v1", ["unit"] = "customer",
                ["arms"] = new JsonArray(
                    new JsonObject { ["name"] = firstArm, ["strategy"] = "test-policy", ["rangeStart"] = 0, ["rangeEnd"] = 5000, ["active"] = 1000 },
                    new JsonObject { ["name"] = secondArm, ["strategy"] = "DefaultDecisionStrategy", ["rangeStart"] = 5000, ["rangeEnd"] = 10000, ["active"] = 1000 })
            }
        };
        return PolicySourceFactory.Create(
            new Dictionary<string, string> { ["test-policy.json"] = PolicyTestContext.MinimalJson().ToJsonString() }, routing.ToJsonString());
    }

    private static IReadOnlyList<PolicyValidationError> Errors(PolicySource source) =>
        FluentActions.Invoking(() => PolicySetBuilder.Build(source, PolicySourceFactory.ExternalStrategies, experimentSecretConfigured: true))
            .Should().Throw<PolicyValidationException>().Which.Errors;

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Build_ValidExperimentIdentity_IsAccepted()
    {
        var set = PolicySetBuilder.Build(Source(), PolicySourceFactory.ExternalStrategies, experimentSecretConfigured: true);

        set.Routing.Experiment.Should().NotBeNull();
        set.Routing.Experiment?.Arms.Select(arm => arm.Name).Should().Equal("control", "candidate");
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("Deposit_AB")]
    [InlineData("-deposit")]
    [InlineData("")]
    public void Build_InvalidExperimentId_ReportsPath(string id)
    {
        Errors(Source(id: id)).Should().ContainSingle(e => e.Path == "routing.json:$.experiment.id");
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("")]
    [InlineData("   ")]
    public void Build_BlankSalt_ReportsPath(string salt)
    {
        Errors(Source(salt: salt)).Should().ContainSingle(e => e.Path == "routing.json:$.experiment.salt");
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData("Control", "candidate", "routing.json:$.experiment.arms[0].name")]
    [InlineData("control", "control", "routing.json:$.experiment.arms[1].name")]
    public void Build_InvalidOrDuplicateArmName_ReportsPath(string firstArm, string secondArm, string expectedPath)
    {
        Errors(Source(firstArm: firstArm, secondArm: secondArm)).Should().ContainSingle(e => e.Path == expectedPath);
    }
}