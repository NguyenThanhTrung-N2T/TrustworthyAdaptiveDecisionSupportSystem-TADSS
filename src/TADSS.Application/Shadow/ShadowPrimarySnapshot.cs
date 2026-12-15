using Shared.DecisionContractSDK.Enums;
using TADSS.Application.Abstractions.Persistence;

namespace TADSS.Application.Shadow;

/// <summary>
/// Dữ kiện của bản <c>PRIMARY</c> vừa ghi mà việc shadow cần để so sánh (P6-88): strategy, trạng thái, mức cọc và cờ fallback.
/// </summary>
/// <param name="StrategyName">Strategy của bản chính.</param>
/// <param name="StrategyStatus">Kết quả gốc của strategy (trước approval window).</param>
/// <param name="Status">Trạng thái cuối cùng trả cho client.</param>
/// <param name="DepositRate">Mức cọc; chỉ có khi <paramref name="Status"/> là <c>APPROVED</c>.</param>
/// <param name="FallbackUsed">Bản chính là fallback (cọc 100 % do sự cố) — khi đó không so được.</param>
public sealed record ShadowPrimarySnapshot(
    string StrategyName,
    DecisionStatus StrategyStatus,
    DecisionStatus Status,
    decimal? DepositRate,
    bool FallbackUsed)
{
    /// <summary>Lấy dữ kiện so sánh từ bản ghi <c>PRIMARY</c>.</summary>
    /// <param name="record">Bản ghi vừa ghi.</param>
    /// <returns>Ảnh chụp của bản ghi.</returns>
    public static ShadowPrimarySnapshot From(DecisionExecutionRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        return new ShadowPrimarySnapshot(record.StrategyName, record.StrategyStatus, record.Status, record.DepositRate, record.FallbackUsed);
    }
}
