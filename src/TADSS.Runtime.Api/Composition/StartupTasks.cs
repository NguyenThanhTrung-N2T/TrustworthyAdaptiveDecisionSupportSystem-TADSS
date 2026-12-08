using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TADSS.Application.Decisions;
using TADSS.Application.Options;
using TADSS.Application.Policies;
using TADSS.Application.Routing;
using TADSS.Application.Shadow;
using TADSS.Application.Strategies;
using TADSS.Infrastructure.Options;
using TADSS.Infrastructure.Persistence;
using TADSS.Runtime.Api.Options;

namespace TADSS.Runtime.Api.Composition;

/// <summary>
/// Việc chạy một lần khi khởi động, sau <c>Build()</c> và trước khi nhận request.
/// </summary>
public static class StartupTasks
{
    /// <summary>Khóa cấu hình cũ đã gỡ (A-03), chỉ còn để cảnh báo khi cấu hình cuối cùng vẫn đặt nó.</summary>
    private const string LegacyActiveStrategyKey = "Tadss:Strategy:ActiveStrategyName";

    /// <summary>
    /// Kiểm tra sớm registry, router strategy và shadow, cảnh báo khóa cấu hình cũ, (khi bật) tự áp migration, (khi bật engine chính sách) nạp bộ chính sách rồi làm nóng đường xử lý quyết định.
    /// </summary>
    public static async Task RunAsync(WebApplication app)
    {
        // A-03: khóa cũ bị bỏ qua, chỉ cảnh báo (không dừng khởi động, không in giá trị)
        if (!string.IsNullOrWhiteSpace(app.Configuration[LegacyActiveStrategyKey]))
        {
            app.Logger.LogWarning(
                "Khóa cấu hình {LegacyKey} đã được thay bằng {ReplacementKey} và bị bỏ qua; xóa khóa cũ khỏi cấu hình.",
                LegacyActiveStrategyKey,
                $"{StrategyRoutingOptions.SectionName}:{nameof(StrategyRoutingOptions.DefaultStrategy)}");
        }

        // Eager startup validation: tham số strategy sai thì registry không dựng được; Tadss:Routing sai (validator, tên strategy lạ) thì router
        // không dựng được → ứng dụng không khởi động
        var registry = app.Services.GetRequiredService<IStrategyRegistry>();
        _ = app.Services.GetRequiredService<IStrategyRouter>();

        // Shadow bật mà Tadss:Shadow:Strategy không có trong registry thì dispatcher không dựng được → không khởi động
        _ = app.Services.GetRequiredService<IShadowDispatcher>();

        // Tiêm lỗi strategy (A-07): cảnh báo khi cờ bật ngoài Testing hoặc nhắm tên strategy lạ; không dừng khởi động
        FaultInjectionStartupCheck.Log(
            app.Logger,
            app.Environment,
            app.Services.GetRequiredService<IOptions<FaultInjectionOptions>>().Value,
            registry.All.Select(registered => registered.Strategy.StrategyName).ToArray());

        // API key rỗng ở Development/Testing: vẫn khởi động (validator cho phép) nhưng mọi request /api/* sẽ bị 401, nên cảnh báo rõ
        if (app.Services.GetRequiredService<IOptions<SecurityOptions>>().Value.ApiKeys.Count == 0)
        {
            app.Logger.LogWarning(
                "{Section}:ApiKeys đang rỗng: mọi request /api/* sẽ bị 401. Cấp khóa qua biến môi trường Tadss__Security__ApiKeys__0__ClientId/KeySha256 hoặc file cấu hình dev.",
                SecurityOptions.SectionName);
        }

        // Tự áp migration khi khởi động — chỉ bật cho database thử dùng một lần (verify-expose.sh, Testcontainers, chế độ đánh giá); Neon/staging giữ mặc định false
        if (app.Services.GetRequiredService<IOptions<DatabaseOptions>>().Value.ApplyMigrationsOnStartup)
        {
            app.Logger.LogWarning(
                "Tadss:Database:ApplyMigrationsOnStartup đang bật: tự áp migration khi khởi động chỉ dùng cho database thử dùng một lần (Testcontainers, verify-expose.sh, chế độ đánh giá), không bật cho Neon.");
            using var migrationScope = app.Services.CreateScope();
            await migrationScope.ServiceProvider.GetRequiredService<TadssDbContext>().Database.MigrateAsync();
        }

        // Engine chính sách (Tadss:Policies:Enabled): nạp bộ chính sách SAU migration (bảng policy_sets phải có để ghi bộ trước khi dùng) và TRƯỚC khi làm nóng
        // và nhận request, để mọi quyết định (kể cả lượt làm nóng) dùng snapshot chính sách; tắt thì không làm gì
        await LoadPoliciesAsync(app);

        // Làm nóng sau migration và trước khi nhận request: instance lạnh không bắt những request đầu tiên gánh chi phí khởi tạo (Tadss:Warmup);
        // lỗi hay hết ngân sách chỉ là cảnh báo, không chặn khởi động
        await app.Services.GetRequiredService<DecisionPathWarmup>().RunAsync(app.Lifetime.ApplicationStopping);
    }

    /// <summary>
    /// Khi <c>Tadss:Policies:Enabled</c> bật: nạp bộ chính sách lần đầu. Kết quả khác <see cref="PolicyReloadOutcome.Activated"/> (bộ sai, thiếu file, ghi kho lỗi) thì
    /// ném <see cref="InvalidOperationException"/> làm ứng dụng không khởi động (cùng tinh thần fail-fast với cấu hình sai; bộ nạp đã log từng lỗi kèm đường dẫn).
    /// Nạp xong mới kiểm strategy shadow có trong snapshot không (bộ nạp đổi snapshot nên phải kiểm sau đó).
    /// </summary>
    private static async Task LoadPoliciesAsync(WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<PolicyOptions>>().Value;
        if (!options.Enabled)
        {
            return;
        }

        var outcome = await app.Services.GetRequiredService<PolicySnapshotLoader>().LoadAsync(app.Lifetime.ApplicationStopping);
        if (outcome != PolicyReloadOutcome.Activated)
        {
            throw new InvalidOperationException(
                $"Bộ chính sách trong thư mục '{options.Directory}' (cấu hình {PolicyOptions.SectionName}) không nạp được lúc khởi động (kết quả: {outcome}); " +
                "ứng dụng không khởi động. Xem các dòng cảnh báo của PolicySnapshotLoader ngay trước đó để biết từng lỗi và đường dẫn của nó.");
        }

        app.Services.GetRequiredService<ShadowDispatcher>().EnsureShadowStrategyResolvable();
    }
}
