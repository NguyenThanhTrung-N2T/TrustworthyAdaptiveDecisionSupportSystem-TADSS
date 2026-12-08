# Epic 6D — Đợt A: Bộ máy chính sách dạng dữ liệu — Plan triển khai

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Thay cách thêm / đổi strategy và luật chọn strategy từ "sửa mã C#, build lại" sang "sửa file chính sách JSON, nạp nóng", với file Default ra **đúng** quyết định như `DefaultDecisionStrategy` hiện tại; phần học rủi ro (đợt B) chưa làm.

**Architecture:** Project mới `TADSS.Policy` (thuần, chỉ phụ thuộc SDK) chứa mô hình file, bộ đọc JSON nghiêm ngặt, bộ đánh giá điều kiện, công thức cọc và `PolicyDecisionStrategy`. Application giữ một **snapshot bất biến** (strategy + bảng định tuyến + phiên bản) lấy một lần cho mỗi request; Infrastructure đọc thư mục `policies/`, lưu `policy_sets`, theo dõi thay đổi. Mặc định cờ `Tadss:Policies:Enabled = false` ⇒ runtime chạy **đúng như hiện nay** (legacy); bật cờ mới dùng bộ máy mới.

**Tech Stack:** .NET 8, System.Text.Json (BCL), EF Core 8 + Npgsql, xUnit + FluentAssertions, Testcontainers (PostgreSQL 16).

**Spec:** [PHASE6_PLAN_6D_ADAPTIVE_POLICY.md](PHASE6_PLAN_6D_ADAPTIVE_POLICY.md) (thiết kế đã duyệt: Q1–Q4, K1–K10, C1–C6, R1–R15, A1/B, Phần 4) và dòng P6-65 của [PHASE6_DESIGN_SPEC.md](PHASE6_DESIGN_SPEC.md).

## Global Constraints

- **Contract v2.0.0 đóng băng**: không đổi `src/Shared.DecisionContractSDK` (public API khóa bởi `docs/contracts/baseline_public_api.txt`), không đổi wire, `openapi-v2.yaml`, `schemas/v2/`. Mã lý do mới được phép (INTEGRATION_SPEC Mục 6).
- **Mặc định không đổi hành vi**: `Tadss:Policies:Enabled` mặc định `false`; khi `false` mọi test hiện có phải đạt nguyên vẹn.
- **Không I/O trong `TADSS.Policy`**; chỉ phụ thuộc SDK; `GenerateDocumentationFile` + `TreatWarningsAsErrors` như project strategy.
- **Build `--warnaserror` 0 warning**; quy ước UT-14: một kiểu public mỗi file, ≤ 250 dòng mỗi file, namespace = project + thư mục.
- **Không SQL thô** (dùng EF / LINQ); migration chỉ tạo, **không tự áp lên Neon**.
- **Một request dùng một snapshot** (K1); **replay idempotency không đánh giá lại**; shadow dùng snapshot của primary.
- **K10**: `PolicyDecisionStrategy.CachePolicy = StrategyCachePolicy.Disabled`.
- **C2**: v1 không có `allowRiskDiscount`; **B**: `risk.*` không được dùng trong cổng. Đợt A **chưa có tầng rủi ro**: bộ đọc từ chối khóa `risk` / `riskModel` (đợt B mở rộng schema theo cách tương thích ngược).
- Tên test: `{Method}_{Scenario}_{Expected}`, FluentAssertions, `[Trait("CatalogId", "<mã>")]` khi có mã danh mục.
- **Không tự commit / push** (rule git-safety): mỗi task dừng ở trạng thái "đã sửa + build + test xanh"; người dùng commit. Gợi ý một commit gộp cho cả đợt, message tiếng Anh.
- Comment / thông điệp hiển thị tiếng Việt; định danh tiếng Anh.

---

## Bản đồ file

| File | Trách nhiệm |
| :--- | :--- |
| **`src/TADSS.Policy/`** (mới) | |
| `TADSS.Policy.csproj` | Project thuần, tham chiếu SDK |
| `Conditions/Condition.cs`, `AllCondition.cs`, `AnyCondition.cs`, `NotCondition.cs`, `CompareCondition.cs`, `CompareOperator.cs` | Mô hình điều kiện |
| `Facts/FieldCatalog.cs`, `FieldType.cs`, `FieldValue.cs` | Danh mục trường có kiểu |
| `Facts/PolicyFacts.cs` | Tính mọi trường của một request một lần (giờ chi nhánh, đặt trước bao lâu…) |
| `Conditions/ConditionEvaluator.cs` | Đánh giá điều kiện trên `PolicyFacts` |
| `Documents/PolicyDocument.cs`, `GateRule.cs`, `BaseRule.cs`, `Adjustment.cs`, `AdjustmentOperation.cs`, `DepositBounds.cs`, `RecommendationSpec.cs` | Mô hình file chính sách |
| `Parsing/PolicyJsonReader.cs` | Đọc JSON nghiêm ngặt (khóa lạ = lỗi) |
| `Parsing/ConditionJsonReader.cs` | Đọc điều kiện |
| `Parsing/PolicyDocumentParser.cs` | Đọc một file chính sách |
| `Parsing/PolicyValidationException.cs`, `PolicyValidationError.cs` | Lỗi có đường dẫn JSON |
| `Validation/PolicyDocumentValidator.cs` | Kiểm ngữ nghĩa (C1, C2, giới hạn phép, luật tới được…) |
| `Engine/PolicyEvaluator.cs` | Cổng ⇒ mức nền ⇒ điều chỉnh ⇒ làm tròn ⇒ chặn |
| `Engine/ReasonTemplate.cs` | Điền `{field}` trong câu lý do |
| `PolicyDecisionStrategy.cs` | `IReservationDecisionStrategy` |
| `Sets/PolicyManifest.cs`, `ManifestEntry.cs`, `ManifestParser.cs` | `manifest.json` |
| `Routing/RoutingDocument.cs`, `RoutingRule.cs`, `Experiment.cs`, `ExperimentArm.cs`, `RoutingDocumentParser.cs` | `routing.json` |
| `Routing/ExperimentBucketer.cs` | HMAC-SHA256 ⇒ ô 0…9999 (K8) |
| `Sets/PolicySet.cs`, `PolicySetBuilder.cs`, `PolicySource.cs` | Ghép manifest + file ⇒ bộ đã kiểm (4 bước K7, phần thuần) |
| **`src/TADSS.Application/`** | |
| `Options/PolicyOptions.cs`, `PolicyOptionsValidator.cs` | `Tadss:Policies` |
| `Abstractions/Policies/IPolicySourceReader.cs` | Port đọc thư mục |
| `Abstractions/Persistence/IPolicySetStore.cs`, `PolicySetRecord.cs` | Port lưu `policy_sets` |
| `Decisions/DecisionSnapshot.cs`, `IDecisionSnapshotProvider.cs`, `DecisionSnapshotHolder.cs` | Snapshot bất biến + giữ / thay nguyên khối |
| `Decisions/LegacySnapshotFactory.cs` | Dựng snapshot từ registry + router hiện có (cờ tắt) |
| `Routing/PolicyRoutingTable.cs` | Bảng định tuyến biên dịch từ `routing.json` |
| `Policies/PolicySnapshotLoader.cs` | Đọc ⇒ kiểm ⇒ lưu ⇒ thay snapshot |
| `Decisions/DecisionService.cs` (sửa) | Lấy snapshot một lần, ghi nguồn gốc |
| `Decisions/DecisionComposition.cs`, `Abstractions/Persistence/DecisionExecutionRecord.cs` (sửa) | Thêm `PolicySetId`, `ExperimentId`, `Arm` |
| `Shadow/ShadowWorkItem.cs`, `ShadowDispatcher.cs`, `ShadowExecutor.cs` (sửa) | Shadow dùng snapshot của primary |
| **`src/TADSS.Infrastructure/`** | |
| `Policies/FilePolicySourceReader.cs` | Đọc `manifest.json` + file liệt kê |
| `Policies/PolicyDirectoryWatcherService.cs` | `BackgroundService`: theo dõi thư mục, gom sự kiện, gọi loader |
| `Persistence/Entities/PolicySetEntity.cs`, `Configurations/PolicySetConfiguration.cs`, `EfPolicySetStore.cs` | Bảng `policy_sets` |
| `Persistence/Entities/DecisionExecutionEntity.cs`, `Configurations/DecisionExecutionConfiguration.cs`, `DecisionAuditMapper.cs` (sửa) | 5 cột nguồn gốc |
| `Persistence/Migrations/<timestamp>_PolicySetsAndDecisionProvenance.cs` | Migration |
| **`src/TADSS.Runtime.Api/`** | |
| `Composition/PolicyServiceCollectionExtensions.cs` | DI theo cờ |
| `policies/` (thư mục nội dung, copy vào output) | `manifest.json`, `routing.json`, `smashcourt-default.json`, `smashcourt-mock.json` |
| **`tests/TADSS.UnitTests/Policy/`**, **`tests/TADSS.IntegrationTests/Policy/`** | Test (chi tiết từng task) |

---

### Task 1: Project `TADSS.Policy` và quy tắc kiến trúc

**Files:**
- Create: `src/TADSS.Policy/TADSS.Policy.csproj`, `src/TADSS.Policy/PolicyAssemblyMarker.cs`
- Modify: `TADSS.slnx`, `Dockerfile` (dòng COPY csproj + lock), `src/TADSS.Application/TADSS.Application.csproj`, `src/TADSS.Runtime.Api/TADSS.Runtime.Api.csproj`, `tests/TADSS.UnitTests/TADSS.UnitTests.csproj`
- Test: `tests/TADSS.UnitTests/Architecture/ProjectReferenceRulesTests.cs`, `StrategyDependencyPurityTests.cs`

**Interfaces:**
- Produces: assembly `TADSS.Policy`, namespace gốc `TADSS.Policy`; `PolicyAssemblyMarker` (lớp tĩnh rỗng để test lấy assembly).

- [ ] **Step 1: Sửa test kiến trúc cho đỏ trước** — trong `ProjectReferenceRulesTests`:

```csharp
private const string Policy = "TADSS.Policy";

private static readonly Dictionary<string, string[]> ProjectReferenceAllowList = new()
{
    [Sdk] = [],
    [Policy] = [Sdk],
    [DefaultStrategy] = [Sdk],
    [MockAlternativeStrategy] = [Sdk],
    [Application] = [Sdk, Policy],
    [Infrastructure] = [Application, Sdk, Policy],
    [RuntimeApi] = [Application, Infrastructure, Sdk, Policy, DefaultStrategy, MockAlternativeStrategy]
};

public static TheoryData<string> SrcProjects => new()
{
    Sdk, Policy, Application, Infrastructure, RuntimeApi, DefaultStrategy, MockAlternativeStrategy
};
```

Thêm test: `TADSS.Policy` không có `PackageReference` nào (giống SDK):

```csharp
[Fact]
[Trait("CatalogId", "UT-14")]
public void PolicyProject_HasNoPackageReferences()
{
    var project = LoadProject(Policy);   // dùng đúng helper đang có trong file để đọc csproj
    PackageReferences(project).Should().BeEmpty("TADSS.Policy là thư viện thuần, chỉ dùng BCL và SDK");
}
```

- [ ] **Step 2: Chạy, thấy đỏ** — `dotnet test TADSS.slnx -c Release --filter "FullyQualifiedName~ProjectReferenceRulesTests"` ⇒ FAIL (không tìm thấy `src/TADSS.Policy/TADSS.Policy.csproj`).

- [ ] **Step 3: Tạo project**

```xml
<!-- src/TADSS.Policy/TADSS.Policy.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <GenerateDocumentationFile>true</GenerateDocumentationFile>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\Shared.DecisionContractSDK\Shared.DecisionContractSDK.csproj" />
  </ItemGroup>
</Project>
```

```csharp
// src/TADSS.Policy/PolicyAssemblyMarker.cs
namespace TADSS.Policy;

/// <summary>Đánh dấu assembly bộ máy chính sách dạng dữ liệu (dùng trong test kiến trúc).</summary>
public static class PolicyAssemblyMarker
{
}
```

Thêm `<Project Path="src/TADSS.Policy/TADSS.Policy.csproj" />` vào `TADSS.slnx` (sau SDK); `ProjectReference` tới `TADSS.Policy` trong Application, Runtime.Api và UnitTests; Dockerfile thêm dòng
`COPY ["src/TADSS.Policy/TADSS.Policy.csproj", "src/TADSS.Policy/packages.lock.json", "src/TADSS.Policy/"]` ngay sau dòng của SDK.

- [ ] **Step 4: Sinh lock file** — `dotnet restore TADSS.slnx --force-evaluate` (tạo `src/TADSS.Policy/packages.lock.json`, cập nhật lock của các project tham chiếu).

- [ ] **Step 5: Thêm `TADSS.Policy` vào danh sách assembly của `StrategyDependencyPurityTests`** (assembly này không được tham chiếu Infrastructure / ASP.NET Core / EF / Redis / Polly) và của test quy ước file nguồn nếu test đó liệt kê project thủ công.

- [ ] **Step 6: Build + test** — `dotnet build TADSS.slnx -c Release -nologo -v q --warnaserror` ⇒ 0 warning; `dotnet test TADSS.slnx -c Release --no-build --filter "FullyQualifiedName~TADSS.UnitTests.Architecture"` ⇒ PASS.

---

### Task 2: Danh mục trường, `PolicyFacts` và bộ đánh giá điều kiện

**Files:**
- Create: `src/TADSS.Policy/Facts/FieldType.cs`, `FieldValue.cs`, `FieldCatalog.cs`, `PolicyFacts.cs`; `src/TADSS.Policy/Conditions/CompareOperator.cs`, `Condition.cs`, `AllCondition.cs`, `AnyCondition.cs`, `NotCondition.cs`, `CompareCondition.cs`, `ConditionEvaluator.cs`
- Test: `tests/TADSS.UnitTests/Policy/PolicyFactsTests.cs`, `ConditionEvaluatorTests.cs`

**Interfaces:**
- Produces:
  - `enum FieldType { Number, Bool, Text }`
  - `readonly record struct FieldValue(FieldType Type, decimal? Number, bool? Bool, string? Text)` với `static FieldValue Of(decimal)`, `Of(bool)`, `Of(string)`, `static FieldValue Null(FieldType)`, `bool IsNull`
  - `static class FieldCatalog { IReadOnlyDictionary<string, FieldType> Fields; IReadOnlyDictionary<string, IReadOnlySet<string>> EnumValues; bool TryGet(string path, IReadOnlyDictionary<string, FieldType> metadataKeys, out FieldType type); }`
  - `sealed class PolicyFacts { static PolicyFacts From(Reservation r, DecisionContext c); FieldValue Get(string path); }`
  - `abstract record Condition`; `AllCondition(IReadOnlyList<Condition> Items)`; `AnyCondition(IReadOnlyList<Condition> Items)`; `NotCondition(Condition Inner)`; `CompareCondition(string Field, CompareOperator Op, IReadOnlyList<FieldValue> Values, string? RefField)`
  - `enum CompareOperator { Eq, Ne, Lt, Le, Gt, Ge, In, NotIn, Between, Exists }`
  - `static class ConditionEvaluator { static bool Evaluate(Condition c, PolicyFacts f); }`

**Danh mục trường (cố định, khớp contract v2):**

| Đường dẫn | Kiểu | Giá trị |
| :--- | :--- | :--- |
| `totalPrice` | Number | `Reservation.TotalPrice` |
| `currency` | Text | `Reservation.Currency` |
| `channel` | Text (enum `ONLINE`, `WALK_IN`) | `Reservation.Channel` |
| `itemCount` | Number | số item |
| `customer.isGuest` | Bool | |
| `customer.tier` | Text (enum `STANDARD`…`DIAMOND`) | |
| `customer.history.completedCount`, `.noShowCount`, `.cancelledCount`, `.lateCancelledCount`, `.paymentExpiredCount` | Number | **0 khi `History` null** (đúng như Default dùng `?? 0`) |
| `customer.history.exists` | Bool | `History != null` |
| `localHour` | Number | giờ (0–23) của `EarliestStart` theo giờ chi nhánh |
| `dayOfWeek` | Text (enum `MONDAY`…`SUNDAY`) | thứ của `EarliestStart` theo giờ chi nhánh |
| `isPeak` | Bool | `context.Calendar.IsPeak(reservation)` |
| `leadTimeHours` | Number | `(EarliestStart − RequestedAt).TotalHours` (làm tròn 2 chữ số) |
| `durationMinutes` | Number | `max(End) − min(Start)` theo phút |
| `demand.occupancyRate` | Number | null khi `Demand` null |
| `demand.waitlistCount` | Number | null khi `Demand` null |
| `metadata.<khóa>` | Text / Number theo khai báo manifest | null khi thiếu khóa |

Ngữ nghĩa null: mọi phép so sánh với null ⇒ `false`; `Exists` ⇒ `true` khi khác null. `Between` gồm hai đầu.

- [ ] **Step 1: Viết test đỏ** (`ConditionEvaluatorTests`):

```csharp
public class ConditionEvaluatorTests
{
    private static PolicyFacts Facts(decimal price = 500_000m, int noShows = 0, CustomerHistory? history = null, DemandSnapshot? demand = null) =>
        PolicyFacts.From(DomainTestData.Reservation(totalPrice: price, history: history ?? DomainTestData.History(noShow: noShows), demand: demand),
                         new DecisionContext(DateTimeOffset.Parse("2026-11-20T03:00:00Z"), DomainTestData.Calendar()));

    [Theory]
    [InlineData(CompareOperator.Ge, 2_000_000, 2_000_000, true)]
    [InlineData(CompareOperator.Ge, 2_000_000, 1_999_999, false)]
    [InlineData(CompareOperator.Lt, 100, 99, true)]
    public void Evaluate_NumberComparison_MatchesOperator(CompareOperator op, double limit, double price, bool expected)
    {
        var condition = new CompareCondition("totalPrice", op, [FieldValue.Of((decimal)limit)], null);
        ConditionEvaluator.Evaluate(condition, Facts(price: (decimal)price)).Should().Be(expected);
    }

    [Fact]
    public void Evaluate_NullDemand_ComparisonIsFalse_ExistsIsFalse()
    {
        var facts = Facts(demand: null);
        ConditionEvaluator.Evaluate(new CompareCondition("demand.occupancyRate", CompareOperator.Ge, [FieldValue.Of(0m)], null), facts).Should().BeFalse();
        ConditionEvaluator.Evaluate(new CompareCondition("demand.occupancyRate", CompareOperator.Exists, [], null), facts).Should().BeFalse();
    }

    [Fact]
    public void Evaluate_RefComparison_ComparesTwoFields()
    {
        var facts = Facts(history: DomainTestData.History(completed: 3, paymentExpired: 6));
        var condition = new CompareCondition("customer.history.paymentExpiredCount", CompareOperator.Gt, [], "customer.history.completedCount");
        ConditionEvaluator.Evaluate(condition, facts).Should().BeTrue();
    }

    [Fact]
    public void Evaluate_AllAnyNot_ComposeAsBooleanLogic()
    {
        var facts = Facts(price: 3_000_000m, noShows: 1);
        var high = new CompareCondition("totalPrice", CompareOperator.Ge, [FieldValue.Of(2_000_000m)], null);
        var noShow = new CompareCondition("customer.history.noShowCount", CompareOperator.Ge, [FieldValue.Of(2m)], null);
        ConditionEvaluator.Evaluate(new AllCondition([high, noShow]), facts).Should().BeFalse();
        ConditionEvaluator.Evaluate(new AnyCondition([high, noShow]), facts).Should().BeTrue();
        ConditionEvaluator.Evaluate(new NotCondition(noShow), facts).Should().BeTrue();
    }
}
```

`PolicyFactsTests`: `localHour` / `dayOfWeek` theo giờ chi nhánh (UTC+7: 03:00Z ⇒ 10 giờ thứ Sáu), `leadTimeHours`, `durationMinutes` với 2 item, `isPeak` khớp `BranchCalendar.IsPeak`, history null ⇒ các bộ đếm 0 và `customer.history.exists = false`, `metadata.market_segment` khi khai báo / không khai báo. (Nếu `DomainTestData` chưa có tham số `demand`, `history` như trên thì thêm overload trong `tests/TADSS.UnitTests/TestData/DomainTestData.cs`.)

- [ ] **Step 2: Chạy, thấy đỏ** — `dotnet test ... --filter "FullyQualifiedName~TADSS.UnitTests.Policy"` ⇒ FAIL (kiểu chưa tồn tại).

- [ ] **Step 3: Cài đặt.** Lõi của bộ đánh giá:

```csharp
// src/TADSS.Policy/Conditions/ConditionEvaluator.cs
namespace TADSS.Policy.Conditions;

/// <summary>Đánh giá điều kiện trên các trường đã tính sẵn của một request; hàm thuần, không ném với dữ liệu đã qua bộ kiểm.</summary>
public static class ConditionEvaluator
{
    /// <summary>Trả kết quả của điều kiện.</summary>
    /// <param name="condition">Điều kiện đã qua kiểm kiểu.</param>
    /// <param name="facts">Các trường của request.</param>
    public static bool Evaluate(Condition condition, PolicyFacts facts) => condition switch
    {
        AllCondition all => all.Items.All(item => Evaluate(item, facts)),
        AnyCondition any => any.Items.Any(item => Evaluate(item, facts)),
        NotCondition not => !Evaluate(not.Inner, facts),
        CompareCondition compare => Compare(compare, facts),
        _ => throw new ArgumentOutOfRangeException(nameof(condition), condition.GetType().Name, "Loại điều kiện không hỗ trợ.")
    };

    private static bool Compare(CompareCondition c, PolicyFacts facts)
    {
        var left = facts.Get(c.Field);
        if (c.Op == CompareOperator.Exists)
        {
            return !left.IsNull;
        }

        if (left.IsNull)
        {
            return false;
        }

        if (c.RefField is not null)
        {
            var right = facts.Get(c.RefField);
            return !right.IsNull && Ordered(left, right, c.Op);
        }

        return c.Op switch
        {
            CompareOperator.In => c.Values.Any(v => v.Equals(left)),
            CompareOperator.NotIn => c.Values.All(v => !v.Equals(left)),
            CompareOperator.Between => left.Number >= c.Values[0].Number && left.Number <= c.Values[1].Number,
            _ => Ordered(left, c.Values[0], c.Op)
        };
    }

    private static bool Ordered(FieldValue left, FieldValue right, CompareOperator op) => left.Type switch
    {
        FieldType.Number => op switch
        {
            CompareOperator.Eq => left.Number == right.Number,
            CompareOperator.Ne => left.Number != right.Number,
            CompareOperator.Lt => left.Number < right.Number,
            CompareOperator.Le => left.Number <= right.Number,
            CompareOperator.Gt => left.Number > right.Number,
            CompareOperator.Ge => left.Number >= right.Number,
            _ => false
        },
        _ => op switch
        {
            CompareOperator.Eq => left.Equals(right),
            CompareOperator.Ne => !left.Equals(right),
            _ => false   // bộ kiểm không cho phép < > với Bool / Text
        }
    };
}
```

`PolicyFacts.From` tính mọi trường vào một `Dictionary<string, FieldValue>` (metadata: chỉ khóa có trong `Reservation.Metadata`, kiểu ép theo khai báo manifest khi bộ máy dựng facts với `metadataKeys`). Thêm overload `From(Reservation, DecisionContext, IReadOnlyDictionary<string, FieldType> metadataKeys)`; overload hai tham số dùng từ điển rỗng.

- [ ] **Step 4: Test xanh** — `dotnet test ... --filter "FullyQualifiedName~TADSS.UnitTests.Policy"` ⇒ PASS.

---

### Task 3: Mô hình file chính sách, bộ đọc JSON nghiêm ngặt và bộ kiểm ngữ nghĩa

**Files:**
- Create: `src/TADSS.Policy/Documents/*.cs` (theo bản đồ), `src/TADSS.Policy/Parsing/*.cs`, `src/TADSS.Policy/Validation/PolicyDocumentValidator.cs`, `src/TADSS.Policy/Conditions/CompareOperatorText.cs`
- Test: `tests/TADSS.UnitTests/Policy/PolicyDocumentParserTests.cs`, `PolicyDocumentValidatorTests.cs`; helper `tests/TADSS.UnitTests/TestData/PolicyTestContext.cs` (`static PolicyParseContext Default()` = metadata rỗng + mã lý do của SDK, `REPEATED_PAYMENT_EXPIRY`, `POLICY_NOT_APPLICABLE`)

**Interfaces:**
- Consumes: Task 2 (`Condition`, `FieldCatalog`, `FieldType`).
- Produces:
  - `sealed record PolicyDocument(int SchemaVersion, string Name, string Version, string Currency, IReadOnlyList<GateRule> RejectGates, IReadOnlyList<GateRule> ApprovalGates, IReadOnlyList<BaseRule> Base, IReadOnlyList<Adjustment> Adjustments, DepositBounds Bounds)`
  - `sealed record GateRule(string Name, Condition When, string ReasonCode, string Reason, IReadOnlyList<RecommendationSpec> Recommendations)`
  - `sealed record RecommendationSpec(RecommendationType Type, string Text)`
  - `sealed record BaseRule(string Name, Condition? When, decimal Rate, string ReasonCode, string Reason)`
  - `enum AdjustmentOperation { Add, Multiply, CapAt, FloorAt }`
  - `sealed record Adjustment(string Name, Condition When, AdjustmentOperation Op, decimal Value, string ReasonCode, string Reason)`
  - `sealed record DepositBounds(decimal Floor, decimal Ceiling, decimal? Step)`
  - `static class PolicyDocumentParser { static PolicyDocument Parse(ReadOnlySpan<byte> utf8Json, PolicyParseContext context); }`
  - `sealed record PolicyParseContext(IReadOnlyDictionary<string, FieldType> MetadataKeys, IReadOnlySet<string> AllowedReasonCodes)`
  - `sealed class PolicyValidationException : Exception { IReadOnlyList<PolicyValidationError> Errors; }`, `sealed record PolicyValidationError(string Path, string Message)`

**Schema v1 (đợt A)** — khóa lạ ở **mọi cấp** là lỗi:

```json
{
  "schemaVersion": 1,
  "name": "smashcourt-default",
  "version": "2.2.0",
  "currency": "VND",
  "rejectGates":   [ { "name": "...", "when": {}, "reasonCode": "...", "reason": "..." } ],
  "approvalGates": [ { "name": "...", "when": {}, "reasonCode": "...", "reason": "...", "recommendations": [ { "type": "REQUIRE_APPROVAL", "text": "..." } ] } ],
  "base":          [ { "name": "...", "when": {}, "rate": 0.4, "reasonCode": "TIER_DEPOSIT", "reason": "..." }, { "name": "...", "rate": 0.5, "reasonCode": "TIER_DEPOSIT", "reason": "..." } ],
  "adjustments":   [ { "name": "...", "when": {}, "op": "capAt", "value": 0.3, "reasonCode": "OFF_PEAK_DEPOSIT", "reason": "..." } ],
  "bounds": { "floor": 0, "ceiling": 1, "step": 0.05 }
}
```

Điều kiện: `{ "field": "...", "op": "<toán tử>", "value": ... }`, `{ "field": "...", "op": "...", "ref": "<trường>" }`, `{ "all": [ ... ] }`, `{ "any": [ ... ] }`, `{ "not": { ... } }`. Toán tử chữ: `== != < <= > >= in notIn between exists`.

**Quy tắc kiểm** (mỗi lỗi một `PolicyValidationError` có đường dẫn, ví dụ `$.approvalGates[1].when.all[0].field`; gom **tất cả** lỗi rồi mới ném):

| # | Quy tắc |
| :---: | :--- |
| V1 | `schemaVersion = 1`; `name` khớp `^[a-z0-9][a-z0-9-]{2,63}$`; `version` 1…20 ký tự; `currency` khớp `^[A-Z]{3}$` |
| V2 | Trường trong điều kiện thuộc danh mục (Task 2) hoặc `metadata.<khóa>` đã khai báo; kiểu giá trị khớp kiểu trường; enum đúng tập giá trị; `<,<=,>,>=,between` chỉ với Number; `between` đúng 2 giá trị tăng dần; `in/notIn` ≥ 1 giá trị; `exists` không có `value`; `ref` cùng kiểu, không kèm `value` |
| V3 | Độ sâu `all/any/not` ≤ 4; `all/any` ≥ 1 phần tử |
| V4 | Đợt A: khóa `risk`, `riskModel`, `allowRiskDiscount` và mọi trường `risk.*` ⇒ lỗi "chưa hỗ trợ ở đợt A" (C2, D-B) |
| V5 | `base` ≥ 1 luật; **luật cuối không có `when`**, các luật trước bắt buộc có `when` (C1 tương tự: không luật nào sau luật không điều kiện) |
| V6 | Mọi tỷ lệ (`rate`, `value` của `capAt/floorAt`, `floor`, `ceiling`, `step`) ∈ [0, 1] và ≤ 4 chữ số thập phân; `0 ≤ floor ≤ ceiling ≤ 1`; `step` > 0 nếu có |
| V7 | `multiply.value ∈ [0, 10]`; `add.value ∈ [−1, 1]`; ≤ 4 chữ số thập phân |
| V8 | `reasonCode` khớp `^[A-Z][A-Z0-9_]{2,63}$` và thuộc `AllowedReasonCodes` (mã SDK `ReasonCodes.*` + `REPEATED_PAYMENT_EXPIRY` + `POLICY_NOT_APPLICABLE` + mã khai báo trong manifest) |
| V9 | `recommendations` chỉ có ở `approvalGates`; `type` thuộc `RecommendationType` |
| V10 | `name` của luật duy nhất trong file; `reason` 1…500 ký tự; chỗ giữ `{trường}` trong `reason` phải thuộc danh mục |

- [ ] **Step 1: Test đỏ** — `PolicyDocumentParserTests`: đọc đúng file mẫu tối thiểu; mỗi quy tắc V1…V10 một ca sai cho ra đúng đường dẫn lỗi; nhiều lỗi cùng lúc được gom đủ:

```csharp
[Fact]
public void Parse_UnknownKeyAnywhere_ReportsPath()
{
    var json = Minimal().Replace("\"bounds\":", "\"allowRiskDiscount\": true, \"bounds\":");
    var act = () => PolicyDocumentParser.Parse(Encoding.UTF8.GetBytes(json), Context());
    act.Should().Throw<PolicyValidationException>()
       .Which.Errors.Should().ContainSingle(e => e.Path == "$.allowRiskDiscount");
}

[Fact]
public void Parse_BaseWithoutFinalUnconditionalRule_IsRejected()
{
    var json = Minimal().Replace("{ \"name\": \"fallback\", \"rate\": 0.5", "{ \"name\": \"fallback\", \"when\": { \"field\": \"customer.isGuest\", \"op\": \"==\", \"value\": true }, \"rate\": 0.5");
    PolicyDocumentParser.Invoking(_ => PolicyDocumentParser.Parse(Encoding.UTF8.GetBytes(json), Context()))
        .Should().Throw<PolicyValidationException>().Which.Errors.Should().Contain(e => e.Path == "$.base");
}

[Theory]
[InlineData("\"op\": \"multiply\", \"value\": -1")]
[InlineData("\"op\": \"add\", \"value\": 1.5")]
[InlineData("\"op\": \"capAt\", \"value\": 0.12345")]
public void Parse_AdjustmentOutOfBounds_IsRejected(string fragment)
{
    var json = MinimalWithAdjustment(fragment);   // JSON tối thiểu + một adjustment khớp mọi đơn, chèn fragment vào chỗ "op"/"value"
    PolicyDocumentParser.Invoking(_ => PolicyDocumentParser.Parse(Encoding.UTF8.GetBytes(json), Context()))
        .Should().Throw<PolicyValidationException>().Which.Errors.Should().Contain(e => e.Path == "$.adjustments[0].value");
}
```

(`Minimal()` trả JSON tối thiểu hợp lệ gồm 1 luật base không điều kiện; viết trong file test. Ca `Parse_RiskFieldInGate_IsRejectedInStageA` kiểm V4.)

- [ ] **Step 2: Chạy, thấy đỏ.**
- [ ] **Step 3: Cài đặt** `PolicyJsonReader` (bọc `JsonElement`, theo dõi đường dẫn, `RequireOnly(params string[] allowedKeys)` báo khóa lạ), `ConditionJsonReader`, `PolicyDocumentParser` (đọc ⇒ dựng record), `PolicyDocumentValidator` (V5–V10 trên record). Số đọc bằng `JsonElement.GetDecimal()` (văn hóa bất biến, không qua `double`).
- [ ] **Step 4: Test xanh.**

---

### Task 4: Bộ máy quyết định và `PolicyDecisionStrategy`

**Files:**
- Create: `src/TADSS.Policy/Engine/PolicyEvaluator.cs`, `Engine/ReasonTemplate.cs`, `src/TADSS.Policy/PolicyDecisionStrategy.cs`, `src/TADSS.Policy/PolicyReasonCodes.cs`
- Test: `tests/TADSS.UnitTests/Policy/PolicyEvaluatorTests.cs`, `PolicyEvaluatorPropertyTests.cs`, `PolicyDecisionStrategyTests.cs`

**Interfaces:**
- Consumes: Task 2, Task 3.
- Produces:
  - `static class PolicyEvaluator { static StrategyDecision Decide(PolicyDocument doc, PolicyFacts facts); }`
  - `sealed class PolicyDecisionStrategy : IReservationDecisionStrategy` — `PolicyDecisionStrategy(PolicyDocument document, IReadOnlyDictionary<string, FieldType> metadataKeys)`; `StrategyName = document.Name`; `StrategyVersion = document.Version`; `CachePolicy = StrategyCachePolicy.Disabled` (K10).
  - `static class PolicyReasonCodes { const string PolicyNotApplicable = "POLICY_NOT_APPLICABLE"; const string RepeatedPaymentExpiry = "REPEATED_PAYMENT_EXPIRY"; }`

**Thuật toán (C1, C2 đợt A không có rủi ro):**

```csharp
// src/TADSS.Policy/Engine/PolicyEvaluator.cs (lõi)
public static StrategyDecision Decide(PolicyDocument doc, PolicyFacts facts)
{
    var reject = doc.RejectGates.FirstOrDefault(g => ConditionEvaluator.Evaluate(g.When, facts));
    if (reject is not null)
    {
        return StrategyDecision.Reject(reject.ReasonCode, [ReasonTemplate.Render(reject.Reason, facts)]);
    }

    var approval = doc.ApprovalGates.FirstOrDefault(g => ConditionEvaluator.Evaluate(g.When, facts));
    if (approval is not null)
    {
        return StrategyDecision.RequireApproval(
            approval.ReasonCode,
            [ReasonTemplate.Render(approval.Reason, facts)],
            approval.Recommendations.Select(r => new DecisionRecommendation(r.Type, r.Text)).ToArray());
    }

    var baseRule = doc.Base.First(rule => rule.When is null || ConditionEvaluator.Evaluate(rule.When, facts));
    var rate = baseRule.Rate;
    var reasonCode = baseRule.ReasonCode;
    var reasons = new List<string> { ReasonTemplate.Render(baseRule.Reason, facts) };

    foreach (var adjustment in doc.Adjustments.Where(a => ConditionEvaluator.Evaluate(a.When, facts)))
    {
        var next = adjustment.Op switch
        {
            AdjustmentOperation.Add => rate + adjustment.Value,
            AdjustmentOperation.Multiply => rate * adjustment.Value,
            AdjustmentOperation.CapAt => Math.Min(rate, adjustment.Value),
            AdjustmentOperation.FloorAt => Math.Max(rate, adjustment.Value),
            _ => throw new ArgumentOutOfRangeException(nameof(adjustment), adjustment.Op, "Phép điều chỉnh không hỗ trợ.")
        };

        // Mã lý do của quyết định = mã của điều chỉnh CUỐI CÙNG làm đổi tỷ lệ (Default: chỉ ghi OFF_PEAK_DEPOSIT khi thật sự giảm)
        if (next != rate)
        {
            reasonCode = adjustment.ReasonCode;
            reasons.Add(ReasonTemplate.Render(adjustment.Reason, facts));
        }

        rate = next;
    }

    if (doc.Bounds.Step is { } step)
    {
        rate = Math.Ceiling(rate / step) * step;   // làm tròn LÊN theo bước
    }

    rate = Math.Clamp(rate, doc.Bounds.Floor, doc.Bounds.Ceiling);           // trần là giới hạn tuyệt đối
    rate = Math.Round(rate, 4, MidpointRounding.AwayFromZero);               // composer đòi ≤ 4 chữ số thập phân
    return StrategyDecision.Approve(rate, reasonCode, reasons);
}
```

`PolicyDecisionStrategy.EvaluateAsync`: nếu `reservation.Currency != document.Currency` ⇒ trả `StrategyDecision.Approve(1m, PolicyReasonCodes.PolicyNotApplicable, ["Chính sách {name} không áp dụng cho tiền tệ {currency}; áp dụng cọc 100 %."])` (điều chỉnh R6: tự trả, không ném); ngược lại dựng `PolicyFacts.From(reservation, context, metadataKeys)` rồi gọi `PolicyEvaluator.Decide`. Không giữ trạng thái đổi được (test `StrategyImplementations_AreStateless_HaveNoMutableFields` phải nhận cả `PolicyDecisionStrategy`).

- [ ] **Step 1: Test đỏ** — `PolicyEvaluatorTests`: cổng từ chối thắng cổng duyệt dù khai báo sau (C1); trong mỗi nhóm luật đầu tiên khớp thắng; base theo thứ tự, luật cuối bắt mọi trường hợp; `capAt` không giảm ⇒ giữ mã base; `capAt` giảm ⇒ mã của điều chỉnh; nhiều điều chỉnh áp theo thứ tự khai báo; `step` làm tròn lên rồi chặn trần (ví dụ `ceiling 0.83`, `step 0.05`, r = 0.82 ⇒ 0.83); kết quả luôn ≤ 4 chữ số thập phân; tiền tệ khác ⇒ `APPROVED` 1.0 `POLICY_NOT_APPLICABLE`.
  `PolicyEvaluatorPropertyTests` (lưới tất định như `DefaultDecisionPolicyPropertyTests`): với mọi tổ hợp, `rate ∈ [floor, ceiling]`; gọi hai lần cùng đầu vào ⇒ cùng kết quả.
- [ ] **Step 2: Chạy, thấy đỏ.**
- [ ] **Step 3: Cài đặt** như trên; `ReasonTemplate.Render` thay `{đường dẫn}` bằng giá trị đã định dạng (số tiền `#,0.##`, tỷ lệ phần trăm `0.##%` khi tên trường là tỷ lệ).
- [ ] **Step 4: Test xanh**; thêm `PolicyDecisionStrategy` vào dữ liệu của `StrategyDependencyPurityTests` và test không trạng thái.

---

### Task 5: File Default / MockAlternative và test tương đương (O1a phần lưới + replay)

**Files:**
- Create: `src/TADSS.Runtime.Api/policies/smashcourt-default.json`, `smashcourt-mock.json` (đánh dấu `<None Update="policies\**" CopyToOutputDirectory="PreserveNewest" />` trong `TADSS.Runtime.Api.csproj`)
- Create: `tests/TADSS.UnitTests/Policy/DefaultPolicyEquivalenceTests.cs`, `MockPolicyEquivalenceTests.cs`, `tests/TADSS.UnitTests/TestData/PolicyJsonFactory.cs`, `tests/TADSS.UnitTests/TestData/DefaultPolicyGrid.cs` (lưới + `OptionsFor(string)` + `Build(...)` chuyển từ `DefaultDecisionPolicyPropertyTests`, lớp cũ gọi lại lớp này), `tests/TADSS.UnitTests/Policy/ReplayEquivalenceTests.cs`, `tests/TADSS.UnitTests/TestData/SmashCourtReplayCsv.cs`
- Modify: `tests/TADSS.UnitTests/TestData/RepositoryPaths.cs` (thêm `static string PolicyFile(string name)` trỏ `src/TADSS.Runtime.Api/policies/<name>`)

**Interfaces:**
- Consumes: Task 4.
- Produces: `static class PolicyJsonFactory { static string Default(DefaultStrategyOptions o, string name, string version); static string Mock(MockAlternativeStrategyOptions o, string name, string version); }` (sinh JSON tương đương từ options, dùng cho lưới cấu hình).

**File Default** (`smashcourt-default.json`, tương đương **cấu hình bản deploy** P6-59):

```json
{
  "schemaVersion": 1, "name": "smashcourt-default", "version": "2.2.0", "currency": "VND",
  "rejectGates": [
    { "name": "repeated-payment-expiry",
      "when": { "all": [ { "field": "customer.history.paymentExpiredCount", "op": ">=", "value": 5 },
                         { "field": "customer.history.paymentExpiredCount", "op": ">", "ref": "customer.history.completedCount" } ] },
      "reasonCode": "REPEATED_PAYMENT_EXPIRY",
      "reason": "Khách có {customer.history.paymentExpiredCount} lần giữ chỗ hết hạn thanh toán và {customer.history.completedCount} lần hoàn tất (ngưỡng 5)." } ],
  "approvalGates": [
    { "name": "high-value", "when": { "field": "totalPrice", "op": ">=", "value": 2000000 },
      "reasonCode": "HIGH_VALUE_REVIEW", "reason": "Giá trị đơn {totalPrice} {currency} đạt ngưỡng cần duyệt 2,000,000 {currency}.",
      "recommendations": [ { "type": "REQUIRE_APPROVAL", "text": "Manager xem xét đơn giá trị lớn và quyết định mức cọc." } ] },
    { "name": "no-show-history", "when": { "field": "customer.history.noShowCount", "op": ">=", "value": 2 },
      "reasonCode": "NO_SHOW_HISTORY_REVIEW", "reason": "Khách có {customer.history.noShowCount} lần không đến (ngưỡng 2).",
      "recommendations": [ { "type": "REQUIRE_APPROVAL", "text": "Manager xem xét lịch sử không đến của khách và quyết định mức cọc." } ] } ],
  "base": [
    { "name": "guest", "when": { "field": "customer.isGuest", "op": "==", "value": true }, "rate": 0.5, "reasonCode": "TIER_DEPOSIT", "reason": "Áp dụng cọc 50% cho khách vãng lai." },
    { "name": "silver", "when": { "field": "customer.tier", "op": "==", "value": "SILVER" }, "rate": 0.4, "reasonCode": "TIER_DEPOSIT", "reason": "Áp dụng cọc 40% cho hạng SILVER." },
    { "name": "gold", "when": { "field": "customer.tier", "op": "==", "value": "GOLD" }, "rate": 0.3, "reasonCode": "TIER_DEPOSIT", "reason": "Áp dụng cọc 30% cho hạng GOLD." },
    { "name": "premium", "when": { "field": "customer.tier", "op": "in", "value": ["PLATINUM", "DIAMOND"] }, "rate": 0.2, "reasonCode": "TIER_DEPOSIT", "reason": "Áp dụng cọc 20% cho hạng {customer.tier}." },
    { "name": "standard", "rate": 0.5, "reasonCode": "TIER_DEPOSIT", "reason": "Áp dụng cọc 50% cho hạng STANDARD." } ],
  "adjustments": [
    { "name": "off-peak", "op": "capAt", "value": 0.3, "reasonCode": "OFF_PEAK_DEPOSIT",
      "when": { "all": [ { "field": "customer.isGuest", "op": "==", "value": false },
                         { "field": "customer.tier", "op": "in", "value": ["STANDARD", "SILVER"] },
                         { "field": "customer.history.noShowCount", "op": "<=", "value": 0 },
                         { "field": "customer.history.paymentExpiredCount", "op": "<=", "value": 0 },
                         { "field": "isPeak", "op": "==", "value": false } ] },
      "reason": "Giảm cọc giờ thấp điểm cho khách chưa có lịch sử rủi ro: còn 30%." } ],
  "bounds": { "floor": 0, "ceiling": 1 }
}
```

**File Mock** (`smashcourt-mock.json`, tương đương `MockAlternativeStrategyOptions` mặc định): `approvalGates` = `all[isPeak == true, totalPrice >= 1500000]` ⇒ `HIGH_VALUE_REVIEW` kèm hai khuyến nghị `REQUIRE_APPROVAL`, `ALTERNATIVE_SLOT`; `base` = `isPeak == true` ⇒ 0.5 `PEAK_HOUR_DEPOSIT`, cuối ⇒ 0.3 `OFF_PEAK_DEPOSIT`; không điều chỉnh.

**So sánh tương đương (C5)**: trạng thái, tỷ lệ, `ReasonCode`, danh sách **loại** khuyến nghị. Không so câu chữ `reasons`. (Số tiền cọc, hạn duyệt, loại thực thi do runtime tính từ cùng trạng thái và tỷ lệ ⇒ được bảo đảm khi hai trường trên khớp; test tích hợp Task 8 so cả chúng qua API.)

- [ ] **Step 1: Test đỏ**:

```csharp
public class DefaultPolicyEquivalenceTests
{
    public static IEnumerable<object[]> Grid() =>
        from configuration in new[] { "deploy", "alternative", "code-default" }
        from customer in DefaultPolicyGrid.Customers()
        from start in DefaultPolicyGrid.Starts()
        from noShow in new[] { 0, 1, 2, 3 }
        from payment in new[] { (0, 12), (1, 12), (4, 12), (5, 12), (6, 12), (0, 0), (4, 0), (5, 0), (6, 0) }
        from price in new[] { 0m, 228_000m, 1_999_999m, 2_000_000m, 2_000_001m }
        select new object[] { configuration, customer!, start, noShow, payment.Item1, payment.Item2, price };

    [Theory]
    [MemberData(nameof(Grid))]
    [Trait("CatalogId", "UT-16")]
    public async Task Decide_SameInput_MatchesCSharpDefault(string configuration, object customer, string start, int noShow, int expired, int completed, decimal price)
    {
        var options = DefaultPolicyGrid.OptionsFor(configuration);
        var csharp = new DefaultDecisionStrategy(options);
        var policy = new PolicyDecisionStrategy(PolicyDocumentParser.Parse(
            Encoding.UTF8.GetBytes(PolicyJsonFactory.Default(options, "smashcourt-default", "2.2.0")), PolicyTestContext.Default()), new Dictionary<string, FieldType>());

        var (reservation, context) = DefaultPolicyGrid.Build(customer, start, noShow, expired, completed, price);
        var expected = await csharp.EvaluateAsync(reservation, context, CancellationToken.None);
        var actual = await policy.EvaluateAsync(reservation, context, CancellationToken.None);

        actual.Status.Should().Be(expected.Status);
        actual.DepositRate.Should().Be(expected.DepositRate);
        actual.ReasonCode.Should().Be(expected.ReasonCode);
        actual.Recommendations.Select(r => r.Type).Should().Equal(expected.Recommendations.Select(r => r.Type));
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void ShippedDefaultFile_EqualsFactoryOutputForDeployOptions()
    {
        // File đi kèm image phải đúng là cấu hình deploy: so record sau khi đọc, không so chuỗi JSON
        var shipped = PolicyDocumentParser.Parse(File.ReadAllBytes(RepositoryPaths.PolicyFile("smashcourt-default.json")), PolicyTestContext.Default());
        var fromOptions = PolicyDocumentParser.Parse(Encoding.UTF8.GetBytes(
            PolicyJsonFactory.Default(DefaultDecisionStrategyOffPeakDiscountTests.DeployOptions(enabled: true), "smashcourt-default", "2.2.0")), PolicyTestContext.Default());
        shipped.Should().BeEquivalentTo(fromOptions, o => o.Excluding(m => m.Path.EndsWith("Reason")));
    }
}
```

(Lưới dùng chung nằm ở `TestData/DefaultPolicyGrid.cs`; `DefaultDecisionPolicyPropertyTests` gọi lại lớp này để hai bộ test không chép lưới.) `"code-default"` = `new DefaultStrategyOptions()` (giảm cọc tắt). `MockPolicyEquivalenceTests` tương tự với lưới `isPeak × giá`.

`ReplayEquivalenceTests` (O1a, replay 215 đơn): đọc `data/private/smashcourt_bookings.csv` (gitignore) bằng `SmashCourtReplayCsv` (ánh xạ **cùng quy tắc** với `tools/evidence/replay.py`: `items` JSON, `final_total`, `tier_rank`, `history_*`, `created_at` làm `RequestedAt`; ghi chú tham chiếu dòng của replay.py trong comment lớp); với mỗi đơn so C# Default (cấu hình deploy) và file shipped như trên. **Không có file CSV ⇒ `Skip` có lý do** (máy CI không có dữ liệu riêng), kèm `[Trait("Category", "PrivateData")]`.

- [ ] **Step 2: Chạy, thấy đỏ** (thiếu `PolicyJsonFactory`, file shipped).
- [ ] **Step 3: Viết `PolicyJsonFactory`** (dựng JSON bằng `Utf8JsonWriter` từ options: ngưỡng, tỷ lệ theo hạng, danh sách hạng giảm cọc, ngưỡng lịch sử; **bỏ** cổng từ chối khi `PaymentExpiryRejectThreshold = 0` và điều chỉnh khi `OffPeakDiscountEnabled = false`), file shipped, `SmashCourtReplayCsv`.
- [ ] **Step 4: Test xanh** cho cả lưới (dự tính ban đầu 3 cấu hình × 6 × 10 × 4 × 9 × 5 = 32.400 ca — bản trước ghi nhầm 64.800; thực hiện: 4 cấu hình × 11.100 = 44.400 ca, xem mục Kết quả; chạy dưới vài giây vì thuần). Chạy `ReplayEquivalenceTests` trên máy có dữ liệu: 215/215 khớp ⇒ ghi kết quả vào mục Kết quả cuối file.

---

### Task 6: `manifest.json`, `routing.json` và `PolicySet` (phần thuần của K7, K8)

**Files:**
- Create: `src/TADSS.Policy/Sets/PolicyManifest.cs`, `ManifestEntry.cs`, `ManifestParser.cs`, `PolicySource.cs`, `PolicySet.cs`, `PolicySetBuilder.cs`; `src/TADSS.Policy/Routing/RoutingDocument.cs`, `RoutingRule.cs`, `Experiment.cs`, `ExperimentArm.cs`, `RoutingDocumentParser.cs`, `ExperimentBucketer.cs`
- Create: `src/TADSS.Runtime.Api/policies/manifest.json`, `routing.json`
- Test: `tests/TADSS.UnitTests/Policy/PolicySetBuilderTests.cs`, `RoutingDocumentParserTests.cs`, `ExperimentBucketerTests.cs`

**Interfaces:**
- Consumes: Task 3, Task 4.
- Produces:
  - `sealed record PolicySource(byte[] ManifestBytes, IReadOnlyDictionary<string, byte[]> Files)` (khóa = đường dẫn tương đối trong manifest)
  - `sealed record PolicyManifest(int SchemaVersion, string SetVersion, string Currency, IReadOnlySet<string> ReasonCodes, IReadOnlyDictionary<string, FieldType> MetadataKeys, ManifestEntry Routing, IReadOnlyList<ManifestEntry> Policies)`; `sealed record ManifestEntry(string Path, string Sha256)`
  - `sealed record RoutingDocument(int SchemaVersion, string Default, IReadOnlyList<RoutingRule> Rules, Experiment? Experiment)`; `sealed record RoutingRule(string Name, Condition When, string Strategy)`; `sealed record Experiment(string Id, string Salt, string HashVersion, ExperimentUnit Unit, Condition? When, IReadOnlyList<ExperimentArm> Arms)`; `enum ExperimentUnit { Customer, Reservation }`; `sealed record ExperimentArm(string Name, string Strategy, int RangeStart, int RangeEnd, int Active)`
  - `sealed record PolicySet(string SetVersion, string ContentSha256, string RoutingSha256, PolicyManifest Manifest, RoutingDocument Routing, IReadOnlyList<PolicyDocument> Policies, string ContentJson)`
  - `static class PolicySetBuilder { static PolicySet Build(PolicySource source, IReadOnlySet<string> externalStrategyNames, bool experimentSecretConfigured); }` — ném `PolicyValidationException` gom mọi lỗi.
  - `static class ExperimentBucketer { static int Bucket(byte[] secret, string experimentId, string salt, string unitKey); }` (0…9999)

**Định dạng:**

```json
// manifest.json
{ "schemaVersion": 1, "setVersion": "2026-12-01.1", "currency": "VND",
  "reasonCodes": [], "metadataKeys": {},
  "routing":  { "path": "routing.json", "sha256": "<hex>" },
  "policies": [ { "path": "smashcourt-default.json", "sha256": "<hex>" }, { "path": "smashcourt-mock.json", "sha256": "<hex>" } ] }

// routing.json
{ "schemaVersion": 1, "default": "smashcourt-default", "rules": [] }
```

`experiment` (tùy chọn, tối đa một): `{ "id", "salt", "hashVersion": "HMAC-SHA256-v1", "unit": "customer|reservation", "when"?, "arms": [ { "name", "strategy", "rangeStart", "rangeEnd", "active" } ] }`. Bucket = `HMAC-SHA256(secret, UTF8(id + "|" + salt + "|" + unitKey))`, 8 byte đầu big-endian `ulong` mod 10000. `unit = customer` dùng `CustomerId`, khách vãng lai (không có mã) dùng `ReservationId`. Đơn thuộc nhánh khi `rangeStart ≤ bucket < rangeStart + active`.

**Bốn bước kiểm (K7, phần thuần):**
1. **Schema:** đọc manifest; mọi file trong manifest có trong `Files` và **SHA-256 khớp** (thiếu / lệch ⇒ lỗi tại `$.policies[i].sha256`); đọc từng file chính sách (Task 3) và `routing.json`.
2. **Ngữ nghĩa:** `currency` của mọi file chính sách = `currency` của manifest; `name` các file duy nhất; khóa metadata và mã lý do lấy từ manifest.
3. **Liên kết:** `default`, `rules[].strategy`, `arms[].strategy` thuộc (tên các file chính sách ∪ `externalStrategyNames`, tức hai strategy C# đăng ký sẵn); tên file chính sách không trùng tên strategy C#; `0 ≤ rangeStart < rangeEnd ≤ 10000`, `0 ≤ active ≤ rangeEnd − rangeStart`, các đoạn của nhánh **không chồng nhau**; có `experiment` mà chưa cấu hình bí mật ⇒ lỗi; `hashVersion` khác `HMAC-SHA256-v1` ⇒ lỗi.
4. **Dựng:** `ContentSha256` = SHA-256 của `ManifestBytes` (manifest đã chứa băm của mọi file); `RoutingSha256` = băm của `routing.json`; `ContentJson` = JSON `{ "manifest": <manifest>, "files": { "<path>": <nội dung file> } }` để lưu `policy_sets` (tái lập).

- [ ] **Step 1: Test đỏ** — `PolicySetBuilderTests`: bộ shipped hợp lệ; SHA-256 lệch; file thiếu; currency lệch; trùng tên; định tuyến trỏ strategy không có; nhánh chồng nhau; có experiment mà không có bí mật; `ContentSha256` đổi khi một file đổi. `ExperimentBucketerTests`: tất định (cùng vào ⇒ cùng ô); phân bố gần đều trên 100.000 khóa ngẫu nhiên cố định seed (mỗi phần mười trong 10 % ± 1 %); **tăng `active` từ 1000 lên 2000 giữ nguyên mọi đơn đã thuộc nhánh** (tính trên 10.000 khóa); đổi `salt` ⇒ xáo lại.
- [ ] **Step 2: Chạy, thấy đỏ.**
- [ ] **Step 3: Cài đặt**; tạo `manifest.json` + `routing.json` shipped (tính SHA-256 hai file chính sách bằng `sha256sum` sau khi Task 5 xong).
- [ ] **Step 4: Test xanh.** Thêm test bảo vệ: `ShippedManifest_HashesMatchFiles` (đọc thư mục `policies/` thật) để quên cập nhật băm thì CI đỏ.

---

### Task 7: Lưu `policy_sets` và năm cột nguồn gốc trong audit

**Files:**
- Create: `src/TADSS.Application/Abstractions/Persistence/IPolicySetStore.cs`, `PolicySetRecord.cs`
- Create: `src/TADSS.Infrastructure/Persistence/Entities/PolicySetEntity.cs`, `Configurations/PolicySetConfiguration.cs`, `EfPolicySetStore.cs`
- Modify: `TadssDbContext.cs` (`DbSet<PolicySetEntity> PolicySets`), `Entities/DecisionExecutionEntity.cs`, `Configurations/DecisionExecutionConfiguration.cs`, `DecisionAuditMapper.cs`, `Abstractions/Persistence/DecisionExecutionRecord.cs`, `PersistenceServiceCollectionExtensions.cs`
- Create: migration `<timestamp>_PolicySetsAndDecisionProvenance`
- Test: `tests/TADSS.IntegrationTests/Policy/EfPolicySetStoreTests.cs`, `PolicySetsAppendOnlyTests.cs`

**Interfaces:**
- Produces:
  - `sealed record PolicySetRecord(string SetVersion, string ContentSha256, string ContentJson, DateTimeOffset CreatedAt)`
  - `interface IPolicySetStore { Task<Guid> EnsurePersistedAsync(PolicySetRecord record, CancellationToken ct); }` — **idempotent theo `ContentSha256`**: đã có thì trả id cũ (bắt vi phạm unique `23505` khi hai instance cùng ghi, đọc lại id).
  - `DecisionExecutionRecord` thêm 5 tham số cuối có mặc định null: `Guid? PolicySetId = null, string? ExperimentId = null, string? Arm = null, Guid? RiskTableId = null, string? RiskFallbackReason = null` (đợt A luôn ghi hai cột rủi ro null).

**Schema:**

| Bảng / cột | Kiểu | Ghi chú |
| :--- | :--- | :--- |
| `tadss.policy_sets.id` | `uuid` PK | |
| `set_version` | `varchar(64)` not null | |
| `content_sha256` | `char(64)` not null, **unique** | |
| `content` | `jsonb` not null | `ContentJson` |
| `created_at` | `timestamptz` not null | µs (như `AuditTimestamps`) |
| Trigger chỉ ghi thêm | như `decision_overrides` / `decision_outcomes` (chặn UPDATE / DELETE) | chép đúng mẫu trigger trong migration `DecisionPersistenceV2` |
| `decision_executions.policy_set_id` | `uuid` null, FK `policy_sets(id)` | |
| `decision_executions.experiment_id` | `varchar(64)` null | |
| `decision_executions.arm` | `varchar(64)` null | |
| `decision_executions.risk_table_id` | `uuid` null | FK thêm ở đợt B |
| `decision_executions.risk_fallback_reason` | `varchar(64)` null | |

- [ ] **Step 1: Test đỏ** (Testcontainers, kế thừa `IntegrationTestBase`, `[Collection(TadssInfrastructureCollection.Name)]`): ghi mới trả id; ghi lại cùng băm trả **cùng id**; hai lời gọi song song cùng băm ⇒ một bản ghi, cùng id; `UPDATE`/`DELETE` trên `policy_sets` bị trigger chặn; ghi quyết định có `PolicySetId`, `ExperimentId`, `Arm` rồi đọc lại đúng; quyết định cũ (cột null) vẫn đọc được.
- [ ] **Step 2: Chạy, thấy đỏ.**
- [ ] **Step 3: Cài đặt entity, cấu hình, store, mapper; tạo migration:**
  `ASPNETCORE_ENVIRONMENT=Testing ConnectionStrings__DefaultConnection="Host=localhost;Database=x" dotnet ef migrations add PolicySetsAndDecisionProvenance --project src/TADSS.Infrastructure --startup-project src/TADSS.Runtime.Api`
  rồi thêm tay đoạn tạo trigger chỉ ghi thêm (chép mẫu `DecisionPersistenceV2`). **Không** chạy `database update` lên Neon.
- [ ] **Step 4: Test xanh** — `dotnet test TADSS.slnx -c Release --no-build --filter "FullyQualifiedName~TADSS.IntegrationTests"` (cần Docker). Thực hiện: test nằm ở `Migrations/PolicySetSchemaTests.cs` và `Persistence/EfPolicySetStoreTests.cs` (mã IT-16), xem mục Kết quả.

---

### Task 8: Snapshot bất biến, `DecisionService` và shadow dùng chung snapshot (K1)

**Files:**
- Create: `src/TADSS.Application/Decisions/DecisionSnapshot.cs`, `IDecisionSnapshotProvider.cs`, `DecisionSnapshotHolder.cs`, `LegacySnapshotFactory.cs`, `SnapshotRoute.cs`
- Modify: `Decisions/DecisionService.cs`, `Decisions/DecisionComposition.cs`, `Decisions/DecisionResponseComposer.cs` (truyền 3 trường nguồn gốc vào record), `Decisions/DecisionPathWarmup.cs`, `Shadow/ShadowWorkItem.cs`, `Shadow/ShadowDispatcher.cs`, `Shadow/ShadowExecutor.cs`, `ApplicationServiceCollectionExtensions.cs`
- Test: `tests/TADSS.UnitTests/Application/Decisions/DecisionSnapshotTests.cs`, `DecisionServiceSnapshotTests.cs`, `tests/TADSS.UnitTests/Application/Shadow/ShadowSnapshotTests.cs`

**Interfaces:**
- Produces:
  - `sealed record SnapshotRoute(RegisteredStrategy Strategy, string? RuleName, string? ExperimentId, string? Arm)`
  - `sealed class DecisionSnapshot { IReadOnlyDictionary<string, RegisteredStrategy> Strategies; Guid? PolicySetId; string? PolicySetVersion; string? PolicySetContentSha256; string? RoutingVersion; SnapshotRoute Route(Reservation reservation, DecisionContext context); bool TryResolve(string name, out RegisteredStrategy strategy); }` — `Route` dùng hàm định tuyến truyền vào lúc dựng (`Func<Reservation, DecisionContext, SnapshotRoute>`).
  - `interface IDecisionSnapshotProvider { DecisionSnapshot Current { get; } }`
  - `sealed class DecisionSnapshotHolder : IDecisionSnapshotProvider { void Swap(DecisionSnapshot next); }` (dùng `Volatile.Write` / `Volatile.Read`).
  - `static class LegacySnapshotFactory { static DecisionSnapshot Create(IStrategyRegistry registry, IStrategyRouter router); }` — `PolicySetId = null`, route qua `router.Route(reservation)` (bảng định tuyến nạp nóng của `Tadss:Routing` giữ nguyên hành vi).
  - `ShadowWorkItem` thêm tham số `DecisionSnapshot Snapshot`.

**Sửa `DecisionService.EvaluateCoreAsync`** (sau bước idempotency, trước `_itemDurationPolicy`):

```csharp
// K1: lấy snapshot MỘT lần; mọi bước sau (định tuyến, strategy, ghi nguồn gốc, shadow) chỉ dùng biến này
var snapshot = _snapshots.Current;
_itemDurationPolicy.EnsureWithinLimits(reservation);

var nowUtc = AuditTimestamps.TruncateToMicroseconds(_timeProvider.GetUtcNow());
var context = new DecisionContext(nowUtc, _calendar);
var route = snapshot.Route(reservation, context);
var registered = route.Strategy;
// ... evaluator như cũ ...
var composed = _composer.Compose(new DecisionComposition(
    /* các tham số hiện có */,
    PolicySetId: snapshot.PolicySetId,
    ExperimentId: route.ExperimentId,
    Arm: route.Arm));
// ...
_shadowDispatcher.Dispatch(
    registered.Strategy.StrategyName,
    new ShadowWorkItem(request, reservation, requestHash, nowUtc, correlationId, snapshot, activity?.Context));
```

`ShadowExecutor` lấy strategy shadow bằng `item.Snapshot.TryResolve(shadowName, …)`; không có trong snapshot ⇒ bỏ qua, metric `shadow skipped` với lý do `not_in_snapshot` (không ném, INV-8). `ShadowDispatcher` kiểm tên strategy shadow với snapshot **lúc khởi động** (giữ thông báo lỗi hiện có).

`IStrategyRouter` (legacy) vẫn được dùng bên trong `LegacySnapshotFactory`; snapshot legacy được dựng **mỗi khi** bảng định tuyến legacy đổi (đăng ký callback hiện có của `StrategyRouter` hoặc dựng route lười qua `router.Route` nên luôn đọc bảng hiện hành — chọn cách lười: `Route = (r, _) => Map(router.Route(r))`, vì hành vi legacy là đọc bảng hiện hành).

- [ ] **Step 1: Test đỏ:**

```csharp
[Fact]
[Trait("CatalogId", "UT-17")]
public async Task Evaluate_SnapshotSwappedBetweenCallsWithSameKey_ReplaysFirstDecision()
{
    var holder = new DecisionSnapshotHolder(SnapshotWith(rate: 0.5m));
    var service = DecisionServiceFactory.Create(holder);            // TestDoubles: store trong bộ nhớ có idempotency
    var first = await service.EvaluateAsync(Request(), "key-1", null, CancellationToken.None);

    holder.Swap(SnapshotWith(rate: 0.9m));
    var second = await service.EvaluateAsync(Request(), "key-1", null, CancellationToken.None);

    second.Should().BeEquivalentTo(first);
}

[Fact]
[Trait("CatalogId", "UT-17")]
public async Task Evaluate_SnapshotSwappedDuringEvaluation_UsesSnapshotTakenAtStart()
{
    var holder = new DecisionSnapshotHolder(SnapshotWith(rate: 0.5m, onEvaluate: () => holder.Swap(SnapshotWith(rate: 0.9m))));
    var result = await DecisionServiceFactory.Create(holder).EvaluateAsync(Request(), "key-2", null, CancellationToken.None);
    result.Deposit!.Rate.Should().Be(0.5m);
}

[Fact]
[Trait("CatalogId", "UT-17")]
public async Task Shadow_SnapshotSwappedBeforeShadowRuns_UsesPrimarySnapshot() { /* ShadowExecutor nhận item có Snapshot A; holder đã Swap sang B; strategy shadow lấy từ A */ }

[Fact]
public async Task Evaluate_PolicySnapshot_RecordsProvenanceColumns() { /* record ghi PolicySetId, ExperimentId, Arm của route */ }
```

(Test double đặt trong `tests/TADSS.UnitTests/TestDoubles/`: `CallbackStrategy` (strategy trả tỷ lệ cố định, gọi `onEvaluate` trước khi trả) và `DecisionServiceFactory.Create(IDecisionSnapshotProvider)` dựng `DecisionService` với store audit trong bộ nhớ có ràng buộc idempotency, dựa trên các test double `DecisionService` đang có trong thư mục đó.)
- [ ] **Step 2: Chạy, thấy đỏ.**
- [ ] **Step 3: Cài đặt**; DI: `DecisionSnapshotHolder` singleton, `IDecisionSnapshotProvider` trỏ tới nó; cờ tắt ⇒ holder khởi tạo bằng `LegacySnapshotFactory.Create(...)`.
- [ ] **Step 4: Toàn bộ test hiện có phải xanh nguyên vẹn** (cờ tắt) — `dotnet test TADSS.slnx -c Release --no-build` (unit + integration). Đây là bằng chứng "mặc định không đổi hành vi".

---

### Task 9: Bảng định tuyến từ `routing.json` và thí nghiệm (K8)

**Files:**
- Create: `src/TADSS.Application/Routing/PolicyRoutingTable.cs`
- Test: `tests/TADSS.UnitTests/Application/Routing/PolicyRoutingTableTests.cs`

**Interfaces:**
- Consumes: Task 6 (`RoutingDocument`, `ExperimentBucketer`), Task 8 (`SnapshotRoute`).
- Produces: `sealed class PolicyRoutingTable { static PolicyRoutingTable Compile(RoutingDocument doc, IReadOnlyDictionary<string, RegisteredStrategy> strategies, IReadOnlyDictionary<string, FieldType> metadataKeys, byte[]? experimentSecret); SnapshotRoute Route(Reservation reservation, DecisionContext context); }`

**Thứ tự:** (1) có `experiment`, `when` khớp (hoặc không có `when`), ô thuộc một nhánh đang hoạt động ⇒ strategy của nhánh, ghi `ExperimentId`, `Arm`; (2) luật `rules` đầu tiên khớp ⇒ strategy của luật, `RuleName`; (3) `default`.

**Tiền tệ (ghi 07/12 sau soát Task 3–5):** file chính sách gắn một tiền tệ (Default, Mock là `VND`); đơn khác tiền tệ nhận cọc 100 % `POLICY_NOT_APPLICABLE` (R6), trong khi strategy C# chạy được mọi tiền tệ. Nên `routing.json` đi kèm image phải có luật `currency != VND` (hoặc `currency == EUR`) ⇒ strategy C# `DefaultDecisionStrategy` đặt **trước** default là file chính sách, và bộ nạp (Task 10) cảnh báo khi một tiền tệ chỉ đi tới chính sách khác tiền tệ. Thiếu luật này thì lượt đánh giá tính di động (PT chạy bằng EUR, SC7) ra toàn cọc 100 % khi bật cờ chính sách. Test Task 9 thêm ca: đơn EUR ⇒ strategy C#; đơn VND ⇒ chính sách.

- [ ] **Step 1: Test đỏ**: luật đầu tiên khớp thắng; không luật nào ⇒ default; đơn trong nhánh ⇒ strategy nhánh + `ExperimentId`/`Arm`; đơn ngoài mọi nhánh ⇒ đi tiếp luật/default, `ExperimentId` null; khách vãng lai chia theo mã đơn; cùng khách hai đơn ⇒ cùng nhánh (`unit = customer`); `metadata.<khóa>` dùng được trong `when`.
- [ ] **Step 2: Chạy, thấy đỏ.**
- [ ] **Step 3: Cài đặt** (facts dựng một lần mỗi lần `Route`, dùng `PolicyFacts.From(reservation, context, metadataKeys)`).
- [ ] **Step 4: Test xanh.**

---

### Task 10: Nạp lúc khởi động, nạp nóng, cấu hình và metric (K7)

**Files:**
- Create: `src/TADSS.Application/Options/PolicyOptions.cs`, `PolicyOptionsValidator.cs`, `src/TADSS.Application/Abstractions/Policies/IPolicySourceReader.cs`, `src/TADSS.Application/Policies/PolicySnapshotLoader.cs`, `src/TADSS.Application/Policies/PolicyReloadOutcome.cs`
- Create: `src/TADSS.Infrastructure/Policies/FilePolicySourceReader.cs`, `PolicyDirectoryWatcherService.cs`
- Create: `src/TADSS.Runtime.Api/Composition/PolicyServiceCollectionExtensions.cs`
- Modify: `TADSS.Application/Common/TadssMetrics.cs` + `TadssMetricNames.cs`, `Runtime.Api/Program.cs` hoặc `Composition/StrategyServiceCollectionExtensions.cs` (gọi `AddPolicies`), `src/TADSS.Runtime.Api/appsettings.json` (section mặc định `Enabled: false`), `docs/guides/CONFIGURATION_REFERENCE.md` (DOC-4)
- Test: `tests/TADSS.UnitTests/Application/Policies/PolicySnapshotLoaderTests.cs`, `tests/TADSS.IntegrationTests/Policy/PolicyHotReloadTests.cs`, `tests/TADSS.UnitTests/Architecture/ConfigurationDocumentationTests.cs` (tự đỏ nếu quên tài liệu)

**Interfaces:**
- Consumes: Task 6–9.
- Produces:
  - `sealed class PolicyOptions { const string SectionName = "Tadss:Policies"; bool Enabled; string Directory = "policies"; string? ExperimentSecret; int ReloadDebounceMs = 1000; }` + validator (`Directory` không rỗng; `ReloadDebounceMs` 100…60000; `ExperimentSecret` nếu có là base64 ≥ 32 byte).
  - `interface IPolicySourceReader { Task<PolicySource> ReadAsync(CancellationToken ct); }`
  - `sealed class PolicySnapshotLoader { Task<PolicyReloadOutcome> LoadAsync(CancellationToken ct); }`; `enum PolicyReloadOutcome { Activated, Unchanged, Rejected, PersistenceFailed }`
  - Metric `tadss.policy.reloads` (counter, nhãn `outcome`), `tadss.policy.active_set` (gauge = 1 với nhãn `set_version`).

**`PolicySnapshotLoader.LoadAsync`:**
1. `source = await reader.ReadAsync(ct)`.
2. `set = PolicySetBuilder.Build(source, externalNames: tên hai strategy C# đăng ký, secretConfigured)`; `PolicyValidationException` ⇒ log Warning liệt kê đủ lỗi (đường dẫn + thông điệp), metric `Rejected`, **giữ snapshot cũ**, trả `Rejected`.
3. `set.ContentSha256 == holder.Current.PolicySetContentSha256` ⇒ `Unchanged`.
4. `id = await store.EnsurePersistedAsync(...)` (**ghi trước**); lỗi ⇒ `PersistenceFailed`, giữ snapshot cũ.
5. Dựng `PolicyDecisionStrategy` cho từng file + giữ hai strategy C# (để định tuyến quay về C# bằng cách sửa `routing.json`), biên dịch `PolicyRoutingTable`, dựng `DecisionSnapshot` (`PolicySetId = id`, `PolicySetVersion = set.SetVersion`, `RoutingVersion = set.RoutingSha256`), `holder.Swap(next)`, log Information, metric `Activated`.

**Khởi động** (cờ bật): `StartupTasks` gọi `LoadAsync` **trước khi** nhận request; kết quả khác `Activated` ⇒ **không khởi động** (thông báo lỗi đủ đường dẫn), cùng tinh thần fail-fast hiện có. **Đang chạy**: `PolicyDirectoryWatcherService` dùng `FileSystemWatcher` trên `Directory` (lọc `*.json`), gom sự kiện bằng hẹn giờ `ReloadDebounceMs`, gọi `LoadAsync`; lỗi chỉ log + metric, không dừng tiến trình. `FilePolicySourceReader` đọc `manifest.json` rồi **chỉ** các file liệt kê (đường dẫn tương đối, cấm `..` và đường dẫn tuyệt đối).

- [ ] **Step 1: Test đỏ** — `PolicySnapshotLoaderTests` (reader / store giả): bộ hợp lệ ⇒ `Activated`, holder đổi, store được gọi **trước** `Swap`; SHA lệch ⇒ `Rejected`, holder giữ nguyên; store ném ⇒ `PersistenceFailed`, holder giữ nguyên; cùng nội dung lần hai ⇒ `Unchanged`, store không gọi lại. `PolicyHotReloadTests` (Testcontainers + `WebApplicationFactory`, thư mục tạm): khởi động với bộ hợp lệ ⇒ quyết định đầu ghi `policy_set_id`; ghi đè file Default (đổi một tỷ lệ) **cùng** manifest mới ⇒ trong ≤ 5 s quyết định mới dùng tỷ lệ mới và `policy_set_id` mới; ghi file hỏng ⇒ quyết định tiếp tục dùng bộ cũ, metric `Rejected` tăng; ghi file mới nhưng **chưa** sửa manifest ⇒ `Rejected` (SHA lệch), bộ cũ giữ nguyên.
- [ ] **Step 2: Chạy, thấy đỏ.**
- [ ] **Step 3: Cài đặt** + cập nhật `CONFIGURATION_REFERENCE.md` (4 khóa `Tadss:Policies:*`, ghi rõ `ExperimentSecret` là bí mật, chỉ đặt bằng biến môi trường / file bí mật) + `appsettings.json` (`"Policies": { "Enabled": false, "Directory": "policies" }`).
- [ ] **Step 4: Test xanh** (unit + integration + `ConfigurationDocumentationTests`).

---

### Task 11: Đo hiệu năng O6

**Files:**
- Create: `tests/TADSS.UnitTests/Policy/PolicyEvaluationBenchmarkTests.cs`

**Interfaces:**
- Consumes: Task 4, Task 5.

- [ ] **Step 1: Viết test đo, chỉ chạy khi bật** (`TADSS_RUN_BENCH=1`, không thì `Skip` có lý do; `[Trait("Category", "Benchmark")]`): dựng `DefaultDecisionStrategy` (cấu hình deploy) và `PolicyDecisionStrategy` (file shipped, **đã đọc và biên dịch trước**); khởi động 20.000 lần mỗi bên; đo 5 lượt × 200.000 quyết định xen kẽ A B B A A; mỗi lượt ghi p50 / p95 / p99 thời gian một lần `EvaluateAsync` (Stopwatch ticks); ghi kết quả JSON ra `TestResults/policy-bench.json`.
- [ ] **Step 2: Chạy trên máy nhóm** (không chạy việc nặng khác, theo quy tắc đo hiện có): `TADSS_RUN_BENCH=1 dotnet test TADSS.slnx -c Release --no-build --filter "FullyQualifiedName~PolicyEvaluationBenchmarkTests"`.
- [ ] **Step 3: Đối chiếu** p95 chênh ≤ 5 ms (O6); ghi số vào mục Kết quả. (Đo trong tiến trình, không qua HTTP: chênh lệch của bộ máy là phần duy nhất thay đổi; ngân sách SC1 150 ms gồm cả HTTP đã đo ở 6C.)

---

### Task 12: Tài liệu, danh mục test và kiểm cuối đợt A

**Files:**
- Modify: `docs/research/EXPERIMENTAL_DESIGN_AND_BENCHMARK_METHODOLOGY.md` (mã mới **UT-16** bộ máy chính sách + tương đương (UT-15 đã dùng cho quản trị override/outcome), **UT-17** một snapshot mỗi request, **IT-xx** nạp nóng / `policy_sets` — lấy số kế tiếp chưa dùng trong danh mục), `tests/catalog.yaml` (sinh lại), `docs/architecture/SOFTWARE_ARCHITECTURE_SPECIFICATION.md` (project `TADSS.Policy`, snapshot), `docs/architecture/ARCHITECTURE_DECISION_RECORDS.md` + `docs/architecture/adr/ADR-0xx-policy-as-data.md` (số kế tiếp), `docs/contracts/INTEGRATION_SPEC.md` Mục 6 (giá trị `strategyName` có thể là tên file chính sách; mã `POLICY_NOT_APPLICABLE`), `docs/guides/RUNBOOK.md` (bật cờ, quy trình sửa chính sách: ghi file tạm ⇒ đổi tên ⇒ cập nhật manifest sau cùng; quay về C# bằng `routing.json`), `CLAUDE.md` (bảng project), `spec/PHASE6_PLAN_6D_ADAPTIVE_POLICY.md` + mục Kết quả của file này
- Test: `python tools/docs/check_docs.py`, `python perf/board.py catalog` rồi `python perf/board.py check`, `CatalogTraceabilityTests`

- [ ] **Step 1:** Cập nhật tài liệu như trên; ADR ghi bối cảnh (bằng chứng PT 118.674 đơn ra một mức 50 %), quyết định (Hướng 1, K1–K10), hệ quả.
- [ ] **Step 2:** `python perf/board.py catalog` ⇒ `python perf/board.py check` ⇒ đạt; `python tools/docs/check_docs.py` ⇒ DOC-1…3 đạt.
- [ ] **Step 3: Kiểm cuối đợt** — `dotnet build TADSS.slnx -c Release -nologo -v q --warnaserror` (0 warning); `dotnet test TADSS.slnx -c Release --no-build` (unit + integration, cần Docker); `bash tools/expose/verify-expose.sh` và `docker build` image (Dockerfile mới có dòng `TADSS.Policy`); bộ test BE **không cần chạy** (BE không đổi).
- [ ] **Step 4: Ghi mục Kết quả** (cuối file này): số test, kết quả O1a (lưới + replay 215), O2, O6, các lệch khỏi plan nếu có.
- [ ] **Step 5: Gợi ý commit** (người dùng tự commit): `feat(policy): data-driven policy engine with snapshot routing, hot reload and provenance audit (Epic 6D stage A, P6-65)`.

---

## Tiêu chí xong đợt A

| # | Tiêu chí | Bằng chứng |
| :---: | :--- | :--- |
| 1 | Cờ tắt: mọi test hiện có xanh nguyên vẹn | Task 8 Step 4, Task 12 Step 3 |
| 2 | **O1a**: file Default khớp C# trên lưới 4 cấu hình × 11.100 ca = 44.400 ca (6 khách × 10 giờ × 4 × 9 × 5 = 10.800 ô + 300 ô không gửi lịch sử mỗi cấu hình) và replay 215 đơn; file Mock khớp | Task 5 |
| 3 | **O2**: tỷ lệ luôn trong [floor, ceiling], xác định; một snapshot mỗi request; replay không đánh giá lại; shadow dùng snapshot của primary | Task 4, Task 8 |
| 4 | Thêm / sửa chính sách và định tuyến **không build lại**: nạp nóng có kiểm, lỗi giữ bộ cũ | Task 10 |
| 5 | Audit ghi `policy_set_id`, `experiment_id`, `arm`; nội dung bộ chính sách tái lập được từ `policy_sets` | Task 7, Task 10 |
| 6 | **O6**: p95 chênh ≤ 5 ms | Task 11 |

## Sau đợt A (không thuộc plan này)

- **Đưa lên deploy (Q4 bước 2)**, làm ở repo BE `deploy/` khi người dùng chọn thời điểm gộp (lưu ý: không gộp giữa lúc chạy E2E / Phase 8): đặt `Tadss__Policies__Enabled: "true"`, giữ thư mục `policies/` đi kèm image (hoặc gắn thư mục đè), kiểm `tadss-flag.sh status`, so 20 quyết định đầu với bản C# (cùng kết quả).
- **BE gửi `demand`** (Q1): nhánh riêng ở repo BE, độc lập; TADSS bỏ qua khi chưa có luật dùng.
- **Đợt B** (bảng rủi ro, job hiệu chỉnh G0…G5, kích hoạt / quay về, đánh giá E1 kèm O1b, O3–O5): plan riêng `PHASE6_PLAN_6D-B_*.md`, viết sau khi đợt A xong để dùng đúng kiểu đã có.

## Kết quả

**Đợt A đã code xong 12/12 task** (06–07/12/2026, nhánh `feat/phase-6d-adaptive-policy`, thư mục chính `TADSS-Runtime`). Task 1–7 đã commit (commit đầu `5f22337`, mốc trước Task 8 là `c241710`); Task 8–12, review cuối của cả đợt và đợt bổ sung test 08/12 (mục dưới) commit cùng nhau ngày 08/12/2026. Kết quả kiểm cuối (08/12/2026):

| Kiểm | Kết quả |
| :--- | :--- |
| `dotnet build TADSS.slnx -c Release -nologo -v q --warnaserror` | 0 cảnh báo, 0 lỗi |
| `dotnet test TADSS.slnx -c Release --no-build` (Docker bật) | Unit **2.425 đạt**, 0 lỗi, **1 bỏ qua** (benchmark O6, chỉ chạy khi `TADSS_RUN_BENCH=1`); tích hợp **287 đạt**, 0 lỗi (07/12: 2.381 và 275; phần thêm là đợt bổ sung test 08/12). Test chập chờn đã biết `InfrastructureLatencyTests.PostDecision_PostgresLatency300Ms_CorrectSingleRecords` không xảy ra ở lượt này |
| Coverage (coverlet, cả hai bộ test) so với `develop` | Dòng **99,0 %** (develop 99,0 %), nhánh **92,1 %** (develop 90,7 %); `TADSS.Policy` 99,2 % dòng, 97,2 % nhánh. Mọi test của `develop` (2.235 ca) đạt nguyên vẹn trên nhánh. Dòng còn chưa phủ chỉ là nhánh `_ => throw` mặc định của switch, thành viên record do compiler sinh, và chỗ phòng tranh chấp luồng của hệ điều hành trong bộ theo dõi thư mục / bộ gom sự kiện |
| `python perf/board.py catalog` rồi `check` | Danh mục sinh lại (214 mã, đổi 3 dòng UT-16, UT-17, IT-16); `check`: "catalog khớp methodology, 3 dashboard khớp nguồn, mọi panel có mô tả 6 ý, ghi nhận thủ công hợp lệ" |
| `python tools/docs/check_docs.py`, `python -m pytest -q tools/docs` | DOC-2 đạt; DOC-1 (8 vấn đề) và DOC-3 (12 vấn đề) chỉ nằm trong thư mục chưa theo dõi `docs/planning/archive/khoa-luan-nhap/` (không thuộc đợt này), không có vấn đề ở file đã sửa; pytest `tools/docs` 34 đạt. Test DOC-4 (`ConfigurationDocumentationTests`) nằm trong lượt unit và đạt |
| `docker build` image runtime (tag tạm `tadss-runtime:6d-a-check`, không đẩy) | Build thành công (4 phút 8 giây, 193 MB). `/app/policies/` có đủ 4 file (`manifest.json`, `routing.json`, `smashcourt-default.json`, `smashcourt-mock.json`), băm SHA-256 trong image khớp manifest và không có CRLF. `tools/ci/check-image.sh`: đạt OPS-01 (không file bí mật), OPS-02 (user non-root), nhãn revision. Image tạm đã xóa sau khi kiểm |
| `bash tools/expose/verify-expose.sh` | **Không chạy.** Script tự chứa (project compose riêng, Postgres / Redis dùng một lần, không ngrok, không Neon) nhưng gắn một container tên dịch vụ `tadss-runtime` vào mạng `smashcourt-network` dùng chung, trên chính máy đang chạy bản deploy (có `tadss-runtime`, `smashcourt-be`, `smashcourt-ai` đang chạy): tên DNS có thể trùng với container deploy (chính script cũng ghi nhận rủi ro này ở dòng 232). Không chạy để không chạm dịch vụ deploy; job `expose-check` của CI chạy script này. Thay đổi của đợt A không đụng `docker-compose.yml` hay quy tắc expose |

Không chạy gì lên Neon, máy deploy hay `tadss-dev`; migration `PolicySetsAndDecisionProvenance` **chưa áp lên Neon dev** (`ApplyMigrationsOnStartup=false`, người dùng tự áp) và chưa áp lên DB bản deploy (compose deploy đặt `Tadss__Database__ApplyMigrationsOnStartup: "true"` nên lần CD đầu sau khi gộp sẽ tự áp). Image mới **cần** migration này trên mọi database nó ghi vào, kể cả khi cờ chính sách tắt (entity ánh xạ các cột mới; thiếu thì INSERT và truy vấn idempotency lỗi Postgres 42703). Bộ test BE không chạy (BE không đổi).

| Task | Trạng thái | Ghi chú |
| :---: | :--- | :--- |
| 1 | Xong | Project `TADSS.Policy` (chỉ SDK, 0 NuGet), nối vào slnx, Dockerfile, Application, Runtime.Api, test; UT-14 thêm allowlist và test "Policy không gói NuGet" |
| 2 | Xong | `PolicyFacts` có thêm `TryGet` (dùng cho `ReasonTemplate`); số metadata không đọc được theo văn hóa bất biến coi như thiếu |
| 3 | Xong | Hai tầng kiểm, mỗi tầng gom đủ lỗi: tầng đọc (JSON, khóa lạ / lặp / thiếu, kiểu, V2–V4, V9), tầng record `PolicyDocumentValidator` (V1, V5–V8, V10) chỉ chạy khi tầng đọc sạch vì record chưa dựng được. `PolicyReasonCodes` tạo sớm ở Task 3 (tập `BuiltIn` không gồm mã fallback / hết cửa sổ duyệt của runtime) |
| 4 | Xong | Chỗ giữ trong mô tả khuyến nghị cũng được thay; `PolicyDecisionStrategy` chép từ điển metadata khi khởi tạo (không giữ tham chiếu đổi được) |
| 5 | Xong | **O1a đạt**: Default khớp C# trên lưới **4** cấu hình (`deploy`, `alternative`, `code-default`, thêm `no-reject`: tắt cổng từ chối, đổi ngưỡng và tỷ lệ) × 11.100 ca = 44.400 ca (10.800 ca lưới + 300 ca khách không gửi lịch sử, mỗi cấu hình; rộng hơn dự tính 32.400 ca của plan, plan cũ ghi nhầm 64.800); file đi kèm image khớp cấu hình deploy trên lưới và khớp record của file sinh từ tham số (bỏ câu chữ); Mock khớp trên 2 cấu hình × 140 ca; **replay 215/215 đơn khớp** (test chốt đúng 215 đơn). Thử đột biến (đổi mức giảm 0.3 ⇒ 0.35 trong file) làm cả ba test của file đi kèm image đỏ. Lệch plan: lưới chạy thành vòng lặp trong một test mỗi cấu hình thay vì 64.800 dòng `[Theory]` (nạp danh sách test quá chậm); thêm ô "không gửi lịch sử" vì đó là chỗ C# (`?? 0`) và chính sách (bộ đếm 0) dễ lệch; `PrivateDataFactAttribute` tự bỏ qua khi thiếu CSV (xunit 2 không có bỏ qua động) |
| 6 | Xong | `manifest.json` (setVersion `2026-12-07.1`) + `routing.json` (default `smashcourt-default`, luật `other-currency`: đơn khác VND ⇒ `DefaultDecisionStrategy`, theo ghi chú tiền tệ ở Task 9). Thêm so với plan: `.gitattributes` cố định LF cho `policies/*.json` (máy dev `core.autocrlf=true` sẽ đổi byte ⇒ lệch băm); lỗi mang tiền tố tên file (`smashcourt-default.json:$.currency`); `ContentJson` lưu **nguyên văn** từng file (băm lại ra đúng băm của manifest, test kiểm); file hỏng vẫn được đọc tạm `name` để định tuyến không báo thêm lỗi "không có strategy" gây hiểu lầm; chấp nhận BOM UTF-8; bước 3 tách `PolicySetLinkValidator`. Ô chia nhánh khớp giá trị tham chiếu tính bằng Python; `dotnet publish` mang đủ 4 file, giống từng byte |
| 7 | Xong (mã, migration và test tích hợp đã chạy 07/12) | Migration `20261206173003_PolicySetsAndDecisionProvenance` (chưa áp lên Neon dev, do người dùng tự áp; bản deploy tự áp lúc TADSS khởi động nhờ `ApplyMigrationsOnStartup: "true"`; **image mới cần migration này trên mọi database, kể cả khi cờ chính sách tắt**), trigger `trg_ps_append_only` / `trg_ps_no_truncate` dùng lại `reject_mutation()`. Thêm so với plan: CHECK `ck_de_experiment` (`arm` có ⇔ `experiment_id` có; có `experiment_id` thì phải có `policy_set_id`, khớp Task 9 "đơn ngoài mọi nhánh ⇒ `ExperimentId` null"); khóa ngoại `policy_set_id` **không index** (tắt quy ước tự sinh index cho khóa ngoại trong `TadssDbContext`: `policy_sets` không bị xóa, đợt A không truy vấn theo cột này, index thừa trên `decision_executions` tăng khóa lúc lập kế hoạch — P6-53); mã danh mục mới **IT-16**. Lệch plan về vị trí test: schema ở `Migrations/PolicySetSchemaTests.cs`, store ở `Persistence/EfPolicySetStoreTests.cs` (theo cây có sẵn, không mở thư mục `Policy/`). `MigrationIntegrationTests` đổi mốc v1/v2 từ vị trí (`[^2]`) sang tên migration, thêm round-trip cho migration mới. Unit test chốt chặn (danh sách ID migration, cột của `decision_executions`) cập nhật theo; thêm test model cho `policy_sets`, `ck_de_experiment`, FK. `dotnet ef migrations has-pending-model-changes`: không lệch. Tài liệu: `DECISION_PERSISTENCE_INVARIANTS.md` Mục A, A.1, B.6 mới, INV-4, INV-11. **Test tích hợp chạy lần đầu 07/12 (Docker bật): 262/264 đạt (264 test lúc đó); sửa lỗi test IT-15**: `AuditSchemaSql.SchemaFingerprintAsync` so `ordinal_position` của cột, mà `DROP COLUMN` để lại khoảng trống nên Down rồi Up đổi số thứ tự dù cấu trúc như cũ; nay so thứ hạng của cột trong bảng (`row_number()`), chỉ đổi test, không đổi migration. Theo ghi chép tiến độ, lỗi còn lại của lượt đó là test chập chờn đã biết `InfrastructureLatencyTests` (lỗi tạo client trong chính test; chạy lại thì đạt) |
| 8 | Xong | **Snapshot K1.** Kiểu mới ở `TADSS.Application/Decisions`: `SnapshotRoute`, `DecisionSnapshot` (từ điển strategy không phân biệt hoa thường + hàm `Route` + bốn thuộc tính truy vết), `DecisionSnapshotHolder` (`Volatile.Read/Write`), `IDecisionSnapshotProvider`, `LegacySnapshotFactory`. `DecisionService` đọc snapshot **một lần** sau bước idempotency và truyền xuống định tuyến, bản ghi `PRIMARY` (cột `PolicySetId`, `ExperimentId`, `Arm`) và `ShadowWorkItem`; `ShadowExecutor` tra strategy trong snapshot của primary; `DecisionPathWarmup` chạy trên snapshot. 12 test mới (UT-17). Kiểm đột biến (cho `DecisionService` đọc lại holder cho shadow) làm test "đổi snapshot giữa chừng" đỏ. Review: không có việc Critical / Important. **Lệch plan:** (1) spec nói "metric shadow bị bỏ với lý do `not_in_snapshot`" nhưng chưa có metric riêng, nên dùng lại counter `tadss.shadow.dropped` với giá trị nhãn mới `reason="not_in_snapshot"` (không thêm instrument, không đổi dashboard; đã ghi vào `CONFIGURATION_REFERENCE.md` và SAS ở Task 10a / 12); (2) bản `SHADOW` để trống ba cột truy vết (plan chỉ nói bản `PRIMARY`) |
| 9 | Xong | **`PolicyRoutingTable`** (`TADSS.Application/Routing`): `Compile(RoutingDocument, strategy, khóa metadata, bí mật)` và `Route(Reservation, DecisionContext) → SnapshotRoute`; thứ tự **thí nghiệm trước, rồi luật đầu tiên khớp, rồi mặc định** (`Route` xét thí nghiệm trước luật; đảo thứ tự làm test "luật và nhánh cùng khớp ⇒ nhánh thắng" đỏ); đơn vị chia nhánh là `CustomerId` dạng `ToString("D")` với khách đăng nhập, `ReservationId` với khách vãng lai hoặc `unit=reservation` (định dạng này là một phần của khả năng tái lập ô băm); tên strategy lạ hay thí nghiệm thiếu bí mật ⇒ `InvalidOperationException` tiếng Việt nêu mọi vị trí lỗi. 20 test (UT-16) sau 3 vòng sửa của review (xét thí nghiệm trước luật có test; sao chép khóa metadata và bí mật khi biên dịch; test nêu rõ không khóa kiểu so sánh của bản sao). Còn nhắc: luật tham chiếu khóa metadata lệch hoa thường với khai báo sẽ ném ở `Route` chứ không ở `Compile` (không xảy ra qua bộ nạp vì bộ kiểm đã ràng điều kiện với khóa khai báo) |
| 10 | Xong (tách 10a / 10b so với plan) | Plan để Task 10 là một việc; vì quá lớn cho một lượt nên tách **10a (Application)** và **10b (Infrastructure + composition root)**. **10a:** `PolicyOptions` + validator (`Tadss:Policies`: `Enabled`, `Directory`, `ExperimentSecret` base64 ≥ 32 byte, `ReloadDebounceMs` 100..60000; thông báo không in bí mật), port `IPolicySourceReader`, `PolicySnapshotLoader` (năm bước; `PolicyReloadOutcome`: `Activated`, `Unchanged`, `Rejected`, `PersistenceFailed`; chỉ hủy của caller lan ra), metric `tadss.policy.reloads{outcome}` + `tadss.policy.active_set{set_version}` (kèm hai panel Grafana vì OB-1 đòi mỗi instrument một panel), `DecisionPathWarmup` chạy trên snapshot, `ShadowDispatcher.EnsureShadowStrategyResolvable()`; `CONFIGURATION_REFERENCE.md` có mục `Tadss:Policies`. **10b:** `FilePolicySourceReader` (chỉ đọc file manifest liệt kê, đường dẫn không an toàn bị từ chối, thử lại ngắn khi file bị khóa), `PolicyReloadDebouncer`, `PolicyDirectoryWatcherService` (`FileSystemWatcher` + theo dõi thư mục cha), `AddPolicies` ở `Composition/`, `StartupTasks.LoadPoliciesAsync`, tham chiếu `TADSS.Infrastructure` → `TADSS.Policy`. **Lệch plan / quyết định:** (1) bộ nạp là **singleton** và mở một DI scope mỗi lần ghi (`IPolicySetStore` là scoped); (2) `PolicySnapshotLoader`, reader và watcher chỉ được `AddPolicies` đăng ký **khi cờ bật** (cờ tắt không có gì thêm trong DI); holder luôn khởi tạo bằng snapshot legacy, khi bật thì là giá trị đầu cho tới lần nạp lúc khởi động; (3) `ShadowDispatcher` nhận thêm `IOptions<PolicyOptions>`: cờ bật thì không kiểm tên strategy shadow trong constructor (lúc đó snapshot còn legacy) mà `StartupTasks` gọi `EnsureShadowStrategyResolvable()` ngay sau lần nạp thành công, nên vẫn fail-fast; (4) thứ tự khởi động: kiểm registry / router / shadow ⇒ cảnh báo cấu hình ⇒ migration ⇒ **nạp chính sách** ⇒ làm nóng; (5) `Enabled` đọc lúc đăng ký (không nạp lại nóng), nên test tích hợp dùng `UseSetting` (`EarlySettings`); (6) thư mục tương đối tính từ `ContentRootPath` (`dotnet run`: thư mục dự án, nên sửa file nguồn được nạp nóng ở dev; Docker: `/app`); (7) watcher dùng `Filter="*"` rồi tự lọc `.json` cho tên mới hoặc cũ, để đổi tên khỏi `.json` cũng kích hoạt. Test: 11 ca tích hợp `PolicyHotReloadTests` (IT-16) trên host thật + Testcontainers; kiểm đột biến bỏ `AddHostedService`, bỏ `LoadPoliciesAsync`, bỏ `EnsureShadowStrategyResolvable` đều làm test tương ứng đỏ. Đã sửa trong lúc làm: bộ theo dõi vượt trần 250 dòng của UT-14 (tách `TryCreate` / `Guarded`); test debouncer chập chờn khi cả suite chạy (continuation xunit xếp sau test khác, nên viết đồng bộ + chờ có thăm dò). Review: 10a một vòng sửa (test hủy bị rỗng; đường thí nghiệm / bí mật của bộ nạp chưa được kiểm), 10b sạch. **Cảnh báo tiền tệ** (plan Task 9 / 10 nhắc nhưng chưa làm ở lượt đầu; làm ở đợt sửa cuối): `RoutingCurrencyCheck` (`Application/Policies`) làm `PolicySnapshotLoader` ghi một Warning, **không từ chối** (metric vẫn `activated`), khi thí nghiệm có `when` không nhắc tới `currency` (thí nghiệm xét trước luật) hoặc `default` là chính sách mà không luật nào điều kiện theo `currency`; bộ đi kèm image không bị cảnh báo; 9 test mới (`PolicySnapshotLoaderCurrencyWarningTests`, UT-16), bỏ lời gọi kiểm thì 4 test đỏ |
| 11 | Xong | **O6.** `PolicyEvaluationBenchmarkTests` (UT-16, `Category=Benchmark`, `BenchmarkFactAttribute` chỉ chạy khi `TADSS_RUN_BENCH=1`, ngược lại báo Skipped có lý do): 5 vòng, mỗi vòng 200.000 quyết định mỗi bên trên lưới 11.100 đơn, bên đo trước đảo theo mẫu A B B A A, làm ấm 20.000 lần mỗi bên; kiểm trung vị của p95 chênh lệch (chính sách trừ C#) ≤ 5.000 µs; ghi `TestResults/policy-bench.json` (khóa PascalCase). Chỉ đo trong tiến trình (không HTTP) theo plan |
| 12 | Xong | Tài liệu (kèm đợt sửa cuối: cảnh báo tiền tệ, bộ theo dõi, đối chiếu tài liệu với mã): methodology (viết lại ba dòng UT-16, UT-17, IT-16; sinh lại `tests/catalog.yaml`), SAS (project `TADSS.Policy`, snapshot / bộ nạp / bộ theo dõi, Mục 4.4.5 thứ tự khởi động, Mục 5 phụ thuộc), ADR-014 (`adr/ADR-014-policy-as-data.md` + bảng và mục tóm tắt trong `ARCHITECTURE_DECISION_RECORDS.md` + dòng kiểm kê `docs/README.md`), INTEGRATION_SPEC (Mục 3.3 dòng `strategyName`, `reasonCode`; Mục 6 ghi `strategyName` có thể là tên file chính sách và mã `POLICY_NOT_APPLICABLE`), RUNBOOK mục 2.7 mới (bật cờ, quy trình sửa, quay về C#, tín hiệu lỗi, giới hạn symlink / bind mount), `CLAUDE.md` + skill `tadss-architecture` (bảng project, ghi Infrastructure → Policy), trạng thái ở `PHASE6_PLAN_6D_ADAPTIVE_POLICY.md` và dòng P6-65 của `PHASE6_DESIGN_SPEC.md` (không thêm mã P6-xx mới) và mục Kết quả này; kiểm cuối ở bảng đầu mục |

### Đợt bổ sung test 08/12/2026

Sau review cuối, đo coverage từng dòng của mã mới rồi viết test cho mọi nhánh chạy tới được mà chưa có test (UT-16, IT-12, IT-16):

- **Bộ đọc file:** JSON hỏng và sai dạng ở từng cấp của `routing.json` (gốc, `rules`, phần tử luật, `experiment`, `unit`, `arms`, phần tử nhánh), `manifest.json` (gốc, `metadataKeys` không phải object hoặc khóa lặp, mục `routing` / `policies` không phải object) và file chính sách (`field` không phải chuỗi, điều kiện con sai trong `any` / `not`, `recommendations` không phải mảng hoặc phần tử không phải object); tên luật rỗng / quá 64 ký tự; metadata kiểu `bool`.
- **Bộ kiểm liên kết** (`PolicySetLinkValidatorTests`, mới): mã thí nghiệm, muối rỗng, tên nhánh sai dạng hoặc trùng.
- **Hạ tầng:** manifest có gốc / mục sai dạng thì bộ đọc file bỏ qua mục đó; bộ gom sự kiện giải phóng hai lần; bộ theo dõi khi thư mục chưa tồn tại lúc khởi động (dựng khi thư mục xuất hiện), khi `FileSystemWatcher` báo lỗi (nạp lại, dựng lại; sau khi dừng thì bỏ qua — `OnWatcherError` mở `internal` để gọi thẳng vì không gây tràn bộ đệm xác định được), khi lỗi bất ngờ lúc dựng (chỉ log, host không dừng); `ShadowDispatcher` lấy mẫu với `SampleRate` 0,5 và nuốt lỗi bất ngờ (lỗ hổng có từ `develop`); `EfPolicySetStore` ném lỗi ghi không phải trùng khóa (`set_version` quá dài, Postgres 22001) mà không ghi dòng.
- **Tương đương qua API** (`PolicyApiParityTests`, IT-16, mới): hai host thật dùng chung PostgreSQL + Redis + đồng hồ, một host bật chính sách (bộ đi kèm image), một host tắt (đường C#), cả hai cấu hình strategy như bản deploy; 11 ca nghiệp vụ (GOLD, PLATINUM, SILVER cao điểm / thấp điểm, STANDARD thấp điểm sạch / có một lần không đến, khách vãng lai, đơn giá trị lớn, lịch sử không đến, nhiều lần hết hạn thanh toán, đơn EUR định tuyến sang C#) cho đúng trạng thái, tỷ lệ, `reasonCode` mong đợi và hai host trùng nhau trên các trường C5. Lần chạy đầu cho thấy **ca giảm cọc giờ thấp điểm bên chính sách trả hai dòng `reasons`** (lý do theo hạng rồi lý do giảm), bên C# một dòng: đúng thiết kế (bộ đánh giá nối lý do của mỗi điều chỉnh làm đổi tỷ lệ) và nằm ngoài C5 ("không so câu chữ `reasons`"), nên test không so `reasons`; BE chỉ lưu danh sách này (`DepositDecisionResolver` ⇒ cột `bookings.approval_reasons`) và hiển thị cho nhân viên, không xử lý theo số dòng.
- **Dọn mã:** bỏ thuộc tính `PolicyDecisionStrategy.Document` không ai dùng và nhánh `null => null` thừa trong `RoutingDocumentParser`; thêm `TestDoubles/ThrowingLogger` dùng chung.

### Các cổng đo của đợt A

| Cổng | Kết quả |
| :--- | :--- |
| **O1a** (Task 5) | **Đạt.** Default: 4 cấu hình × 11.100 ca = 44.400 ca và replay 215/215 đơn; Mock: 2 cấu hình × 140 ca; file đi kèm image khớp cấu hình deploy |
| **O2** (Task 4, 8) | **Đạt.** Tỷ lệ luôn trong [floor, ceiling], bốn chữ số lẻ, tất định: `PolicyEvaluatorPropertyTests` trên 5 bộ giới hạn × tổ hợp mức nền và điều chỉnh × lưới yêu cầu. Một snapshot mỗi request, lần gọi lại cùng khóa không đánh giá lại (`Evaluate_SnapshotSwappedBetweenCallsWithSameKey_ReplaysFirstDecision`), bản ghi mang `policy_set_id` của snapshot primary dù snapshot bị thay giữa chừng, shadow dùng snapshot của primary (`DecisionServiceSnapshotTests`, `ShadowSnapshotTests`, UT-17) |
| **O6** (Task 11) | **Đạt.** Máy THANHTRUNG, 8 luồng logic, .NET 8.0.34, Release, 07/12/2026, chỉ đo đánh giá trong tiến trình (không HTTP, không cơ sở dữ liệu). Các vòng 2–5 (ổn định): lượt 1 C# p95 1,1–1,7 µs, chính sách p95 6,4–6,9 µs, chênh 5,1–5,8 µs; lượt 2 (`TestResults/policy-bench.json`) C# p95 0,9–1,1 µs, chính sách 3,8–5,6 µs, chênh 2,9–4,7 µs. **Trung vị p95 chênh trên cả 5 vòng: 5,7 µs (lượt 1) và 4,4 µs (lượt 2)**, so với giới hạn **5 ms**: dư ít nhất khoảng 900 lần (5.000 / 5,7 ≈ 880, 5.000 / 4,4 ≈ 1.140), nên ngưỡng không phân biệt được hai cách làm, chỉ loại trừ chi phí bất thường. Vòng 1 báo riêng vì là khởi động JIT: chậm hơn hẳn ở cả hai bên (p95 chênh 11,6 và 12,3 µs, chính sách p95 14,0 và 13,6 µs) dù đã làm ấm 20.000 lần, và trung vị không bị nó kéo |

### Tiêu chí xong đợt A

| # | Tiêu chí | Trạng thái | Bằng chứng |
| :---: | :--- | :--- | :--- |
| 1 | Cờ tắt: mọi test hiện có xanh nguyên vẹn | **Đạt** | Cờ mặc định tắt (nhưng image mới vẫn cần migration `policy_sets` trên mọi database, xem mục Việc còn lại); holder chỉ chứa snapshot legacy (bọc `IStrategyRouter` như cũ), không đăng ký reader / loader / watcher; unit 2.425 + tích hợp 287 đạt, `--warnaserror` 0 cảnh báo. Test cũ chỉ đổi chữ ký hàm khởi tạo (`DecisionServiceTests`, `ShadowDispatcherTests`, `ShadowExecutorTests`, `DecisionPathWarmupTests`), không đổi khẳng định |
| 2 | **O1a** | **Đạt** | Task 5 (bảng trên) |
| 3 | **O2**, một snapshot mỗi request, replay không đánh giá lại, shadow dùng snapshot của primary | **Đạt** | Bảng cổng đo |
| 4 | Thêm / sửa chính sách và định tuyến không build lại: nạp nóng có kiểm, lỗi giữ bộ cũ | **Đạt** | `PolicyHotReloadTests` (IT-16, 11 ca): đổi file + manifest ⇒ quyết định kế tiếp dùng mức cọc mới trong 5 giây; file hỏng, thiếu cập nhật manifest ⇒ `rejected`, giữ bộ cũ; phục hồi không cần khởi động lại; cùng nội dung ⇒ `unchanged`; khởi động sai ⇒ không khởi động. Chạy cả trên Linux (inotify, CI của PR #17) |
| 5 | Audit ghi `policy_set_id`, `experiment_id`, `arm`; nội dung bộ tái lập được từ `policy_sets` | **Đạt** | IT-16 (`PolicySetSchemaTests`, `EfPolicySetStoreTests`: lưu nguyên văn, cùng băm ⇒ cùng id, trigger, `ck_de_experiment`); `PolicyHotReloadTests` (quyết định đầu ghi `policy_set_id`, dòng `policy_sets` mang `setVersion` của manifest); `PolicySnapshotLoaderExperimentTests` (`ExperimentId`, `Arm` theo ô băm tính độc lập). Bản `SHADOW` không mang cột truy vết (có chủ đích) |
| 6 | **O6**: p95 chênh ≤ 5 ms | **Đạt** | Bảng cổng đo (4,4–5,7 µs) |

### Việc còn lại / theo dõi cho review cuối

- **Đã làm sau review cuối (08/12/2026):** commit `04aa891`, PR #17 vào `develop`: CI Linux đạt mọi job (unit, **tích hợp 287 / 287 trên Linux**, gồm `PolicyHotReloadTests` qua inotify, image, expose, observability, docs, testboard). Migration `PolicySetsAndDecisionProvenance` áp lên **Neon dev** (`dotnet ef database update`) và **DB bản deploy** (TADSS tự áp lúc khởi động). **Q4 bước 2:** BE `aa0cf18` bật `Tadss__Policies__Enabled: "true"` ở `deploy/docker-compose.yml`; CD triển khai TADSS `sha-5f36739`, khởi động lưu rồi kích hoạt bộ `2026-12-07.1`. Thay cho "so 20 quyết định đầu", phát lại **toàn bộ 255** quyết định thật của `DefaultDecisionStrategy` 2.2.0 đã lưu trên deploy qua TADSS đang chạy (gửi từ container BE bằng khóa của BE, giờ chơi dời bội số 7 ngày): **255 / 255 khớp**, thêm 11 ca nghiệp vụ **11 / 11** (OPS-11, `perf/evidence/6D-DEPLOY-20261208/`). **E2E qua FE + BE với cờ bật (08/12 23:17):** nhóm A + B (Playwright, FE production Vercel + bản deploy) **18 / 18 đạt** trong 21,2 phút (E2E-01…04, 07, 08, 10, 12, 13, 14, 23, K-OUT, K-SC6 hai nhóm 0 vi phạm); 18 quyết định BE gửi trong lượt này đều đi qua `smashcourt-default`, có `policy_set_id`, không fallback. Nhóm C chạy lại ban ngày, nhóm D (T7) chưa chạy.
- **Chưa làm / ngoài đợt A:** BE gửi `demand` (Q1), đợt B. `verify-expose.sh` chạy trên CI (job `expose-check` đạt ở PR #17), chưa chạy cục bộ. Hai panel Grafana mới (`tadss.policy.reloads`, `tadss.policy.active_set`) mới được kiểm bằng test OB-1 và job observability của CI.
- **Triển khai nhiều file không nguyên tử** (đọc manifest và file ở hai thời điểm) có thể cho một lần `Rejected` thoáng qua (băm lệch, bộ cũ giữ nguyên), lần nạp sau thành công; RUNBOOK mục 2.7 hướng dẫn đổi tên các file liền nhau và cập nhật manifest sau cùng.
- **Nạp nóng không làm nóng pipeline Polly của strategy mới:** request đầu đi qua strategy mới tạo pipeline lười (làm nóng chỉ chạy lúc khởi động).
- **Bộ theo dõi thư mục:** đã sửa ở đợt cuối: dựng lại watcher chồng nhau không còn rò `FileSystemWatcher` (`InstallDirectoryWatcher` trả bộ bị thay để giải phóng ngoài khóa; 2 test mới, đột biến làm test đỏ). **Đã chạy trên Linux:** 417 test unit về chính sách trong container `mcr.microsoft.com/dotnet/sdk:8.0` (07/12), rồi toàn bộ unit và tích hợp (IT-16 gồm nạp nóng qua inotify) trên CI GitHub của PR #17 (08/12). Còn lại của review 10b: việc `Dispose` bộ theo dõi từ chính handler `Error` chưa kiểm trên Linux (m2), và lỗi của watcher thư mục cha dựng lại watcher thư mục chính chứ không phải watcher cha (m3); test `Reload_SameContentRewritten` có thể đạt dù file không được ghi lại (m5); `WatcherServiceTests` dùng ngủ cố định (m6); thông báo khởi động in thư mục cấu hình chứ không phải thư mục đã phân giải (m8); CTS `_stopping` của bộ gom sự kiện chưa được `Dispose` (m9).
- **Hoán đổi symlink (ConfigMap) hoặc bind mount từ hệ điều hành khác** có thể không phát sự kiện `*.json`; đợt A không có cơ chế thăm dò dự phòng: cách xử lý là khởi động lại hoặc "chạm" một file `.json` được liệt kê (RUNBOOK mục 2.7). Cũng chưa phát hiện symlink nằm trong thư mục trỏ ra ngoài (chỉ kiểm đường dẫn theo chữ).
- **Bản `SHADOW` mang `policy_set_id`, `experiment_id`, `arm` bằng null** (chỉ `PRIMARY` có truy vết). Nếu đợt B cần so sánh nhánh shadow theo bộ chính sách thì phải thêm.
- **Tên chính sách trùng strategy C# không phân biệt hoa thường** (ví dụ `defaultdecisionstrategy`): `PolicySetBuilder` so tên bằng `Ordinal` còn snapshot tra không phân biệt hoa thường, nên bộ vượt bộ kiểm và chỉ bị **bộ nạp** từ chối, **sau khi** đã ghi vào `policy_sets` (dòng mồ côi có chủ đích: bảng chỉ ghi thêm, không bảng nào tham chiếu, nạp lại cùng băm là idempotent). Có thể đưa việc kiểm này vào `PolicySetBuilder` nếu muốn từ chối sớm hơn.
- **Metadata:** INTEGRATION_SPEC Mục 3.3 nói `metadata` không ảnh hưởng quyết định; bộ file đi kèm không khai báo khóa nào nên vẫn đúng, nhưng một bộ chính sách khai báo `metadataKeys` thì `metadata` có ảnh hưởng (đã ghi ở Mục 6). `PolicyDecisionStrategy` không dùng cache nên khác biệt này không làm lệch khóa cache.
- **Việc nhỏ khác đã ghi nhận:** benchmark O6 không ép chạy ở Release, JSON ghi PascalCase, chưa ghi `Stopwatch.Frequency`, vòng 1 chậm do JIT (có thể thêm một lượt làm ấm không tính giờ); test đột biến của `PolicyReloadDebouncer` cho thấy hai guard chồng nhau (giữ làm phòng thủ có chiều sâu); `docs/guides/RUNBOOK.md` còn các sửa dở của người dùng chưa commit (dòng bảng SC6 / Playwright ở mục 7) lẫn với mục 2.7 của Task 12, và `perf/testboard/*` cũng có sửa dở của người dùng: dùng `git add -p` khi commit, không `git add` cả file.

### Commit

TADSS-Runtime: `5f22337`, `c241710` (Task 1–7), `04aa891` (Task 8–12, review cuối, bổ sung test), gộp `develop` qua PR #17; SmashCourt-BE: `aa0cf18` (bật cờ trên deploy).
