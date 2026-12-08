using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using TADSS.Infrastructure.Persistence.Entities;

namespace TADSS.Infrastructure.Persistence;

/// <summary>
/// DbContext của schema <c>tadss</c>: ba bảng audit append-only của quyết định
/// (<c>decision_executions</c>, <c>decision_overrides</c>, <c>decision_outcomes</c>) và bảng bộ chính sách đã nạp
/// (<c>policy_sets</c>, Epic 6D), cũng append-only.
/// </summary>
public class TadssDbContext : DbContext
{
    public TadssDbContext(DbContextOptions<TadssDbContext> options) : base(options)
    {
    }

    public DbSet<DecisionExecutionEntity> DecisionExecutions => Set<DecisionExecutionEntity>();

    public DbSet<DecisionOverrideEntity> DecisionOverrides => Set<DecisionOverrideEntity>();

    public DbSet<DecisionOutcomeEntity> DecisionOutcomes => Set<DecisionOutcomeEntity>();

    public DbSet<PolicySetEntity> PolicySets => Set<PolicySetEntity>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        // Không tự sinh index cho khóa ngoại: mọi index đều khai báo tường minh trong Configurations. Index thừa trên
        // decision_executions làm tăng số khóa mỗi lần lập kế hoạch truy vấn (P6-53); fk_decision_executions_policy_set_id
        // không cần index vì policy_sets chỉ ghi thêm (không có DELETE để kiểm) và đợt A không truy vấn theo cột này.
        configurationBuilder.Conventions.Remove(typeof(ForeignKeyIndexConvention));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema("tadss");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(TadssDbContext).Assembly);
    }
}
