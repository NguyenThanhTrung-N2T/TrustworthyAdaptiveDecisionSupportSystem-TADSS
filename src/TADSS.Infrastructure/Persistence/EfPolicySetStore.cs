using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using TADSS.Application.Abstractions.Persistence;
using TADSS.Application.Exceptions;

namespace TADSS.Infrastructure.Persistence;

/// <summary>
/// Hiện thực EF Core/PostgreSQL của <see cref="IPolicySetStore"/> trên bảng <c>tadss.policy_sets</c> (Epic 6D, K7). Đăng ký scoped:
/// mỗi scope dùng một <see cref="TadssDbContext"/> riêng.
/// <para>
/// Idempotent theo băm nội dung: đọc trước, chưa có thì thêm; hai instance cùng thêm một nội dung thì bên thua gặp unique
/// <c>uq_policy_sets_content_sha256</c> (<c>23505</c>) và đọc lại id của bên thắng. Chỉ thêm, không tạo <c>UPDATE</c>/<c>DELETE</c>;
/// entity luôn được gỡ khỏi change tracker sau khi ghi.
/// </para>
/// <para>
/// Dịch lỗi qua <see cref="PersistenceFailureTranslator"/>: lỗi có thể thử lại → <see cref="PersistenceUnavailableException"/>;
/// mọi lỗi khác giữ nguyên exception gốc.
/// </para>
/// </summary>
public sealed class EfPolicySetStore : IPolicySetStore
{
    private const string UniqueViolation = "23505";
    private const string ContentConstraint = "uq_policy_sets_content_sha256";

    private readonly TadssDbContext _db;
    private readonly ILogger<EfPolicySetStore> _logger;

    /// <summary>
    /// Khởi tạo store trên <paramref name="db"/> của scope hiện tại.
    /// </summary>
    /// <param name="db">DbContext của scope.</param>
    /// <param name="logger">Logger (chỉ ghi loại lỗi và phiên bản bộ chính sách, không ghi nội dung).</param>
    public EfPolicySetStore(TadssDbContext db, ILogger<EfPolicySetStore> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <inheritdoc />
    public Task<Guid> EnsurePersistedAsync(PolicySetRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        return PersistenceFailureTranslator.ExecuteAsync(() => EnsurePersistedCoreAsync(record, cancellationToken), _logger, cancellationToken);
    }

    private async Task<Guid> EnsurePersistedCoreAsync(PolicySetRecord record, CancellationToken cancellationToken)
    {
        // Đường thường gặp (khởi động lại, instance thứ hai): nội dung đã có, không ghi gì
        var existing = await FindIdAsync(record.ContentSha256, cancellationToken);
        if (existing is { } existingId)
        {
            return existingId;
        }

        var entity = DecisionAuditMapper.ToEntity(record);
        _db.PolicySets.Add(entity);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Đã lưu bộ chính sách {SetVersion}.", record.SetVersion);
            return entity.Id;
        }
        catch (DbUpdateException ex) when (IsUniqueViolationOf(ex, ContentConstraint))
        {
            // Một instance khác vừa lưu cùng nội dung: dùng id của bản đó
            _logger.LogInformation("Bộ chính sách {SetVersion} đã được instance khác lưu; dùng bản đã có.", record.SetVersion);
            return await FindIdAsync(record.ContentSha256, cancellationToken)
                ?? throw new InvalidOperationException($"Insert vi phạm {ContentConstraint} nhưng không đọc lại được bộ chính sách đã có.");
        }
        finally
        {
            _db.Entry(entity).State = EntityState.Detached;
        }
    }

    private async Task<Guid?> FindIdAsync(string contentSha256, CancellationToken cancellationToken)
    {
        var ids = await _db.PolicySets
            .AsNoTracking()
            .Where(policySet => policySet.ContentSha256 == contentSha256)
            .Select(policySet => policySet.Id)
            .Take(1)
            .ToListAsync(cancellationToken);

        return ids.Count == 0 ? null : ids[0];
    }

    /// <summary>Đúng khi chuỗi exception chứa unique violation <c>23505</c> của đúng constraint <paramref name="constraintName"/>.</summary>
    private static bool IsUniqueViolationOf(Exception exception, string constraintName)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: UniqueViolation } postgres && postgres.ConstraintName == constraintName)
            {
                return true;
            }
        }

        return false;
    }
}
