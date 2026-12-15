using Microsoft.Extensions.Configuration;
using Shared.DecisionContractSDK.Common;
using Shared.DecisionContractSDK.Decisions;
using Shared.DecisionContractSDK.Domain;
using Shared.DecisionContractSDK.Enums;
using Shared.DecisionContractSDK.Interfaces;
using TADSS.Strategies.Default;
using TADSS.Strategies.RiskAdjusted;
using TADSS.UnitTests.Strategies;
using TADSS.UnitTests.TestDoubles;
using static TADSS.UnitTests.TestData.RiskAdjustedVectors;

namespace TADSS.UnitTests.TestData;

/// <summary>
/// Dựng strategy, nền và đơn cho một ca của <see cref="RiskAdjustedVectors"/>: tham số ánh xạ và bảng thật bind từ <c>appsettings.json</c> của
/// runtime (bảng tổng hợp của file vector thêm vào cùng danh sách), Default bind từ cùng file (hoặc cấu hình deploy), nền giả bằng <see cref="DelegateStrategy"/>.
/// </summary>
internal static class RiskAdjustedVectorStrategies
{
    /// <summary>Lý do của nền giả.</summary>
    public const string StubReason = "Nền giả của test.";

    private static readonly IConfiguration Appsettings = new ConfigurationBuilder()
        .AddJsonFile(RepositoryPaths.Resolve("src", "TADSS.Runtime.Api", "appsettings.json"), optional: false)
        .Build();

    /// <summary>Tham số <c>Tadss:Strategies:RiskAdjusted</c> của appsettings.</summary>
    public static RiskAdjustedStrategyOptions AppsettingsOptions { get; } =
        Appsettings.GetSection("Tadss:Strategies:RiskAdjusted").Get<RiskAdjustedStrategyOptions>()
        ?? throw new InvalidOperationException("appsettings.json thiếu Tadss:Strategies:RiskAdjusted.");

    /// <summary>Tham số <c>Tadss:Strategies:Default</c> của appsettings.</summary>
    public static DefaultStrategyOptions AppsettingsDefaultOptions { get; } =
        Appsettings.GetSection("Tadss:Strategies:Default").Get<DefaultStrategyOptions>()
        ?? throw new InvalidOperationException("appsettings.json thiếu Tadss:Strategies:Default.");

    /// <summary>
    /// Tham số appsettings với bảng đang dùng <paramref name="tableId"/> (bảng thật hoặc bảng tổng hợp của file vector) và nửa đời
    /// <paramref name="halfLifeDays"/> (mặc định của appsettings).
    /// </summary>
    public static RiskAdjustedStrategyOptions Options(string tableId, int? halfLifeDays = null)
    {
        var tables = new Dictionary<string, RiskTableOptions>(AppsettingsOptions.Tables, StringComparer.OrdinalIgnoreCase);
        foreach (var (id, table) in Document.SyntheticTables)
        {
            tables[id] = table;
        }

        var source = AppsettingsOptions;
        return new RiskAdjustedStrategyOptions
        {
            ActiveTable = tableId,
            PLo = source.PLo,
            PHi = source.PHi,
            RLo = source.RLo,
            RHi = source.RHi,
            M = source.M,
            MCustomer = source.MCustomer,
            HalfLifeDays = halfLifeDays ?? source.HalfLifeDays,
            Tables = tables,
        };
    }

    /// <summary>Quyết định nền của ca theo nguồn (<c>default</c>, <c>default-deploy</c>, <c>stub</c>).</summary>
    public static IReservationDecisionStrategy Base(RiskVector vector) => vector.BaseSource switch
    {
        "default" => new DefaultDecisionStrategy(AppsettingsDefaultOptions),
        "default-deploy" => new DefaultDecisionStrategy(DefaultDecisionStrategyOffPeakDiscountTests.DeployOptions()),
        "stub" => Stub(vector.BaseStatus switch
        {
            DecisionStatus.APPROVED => StrategyDecision.Approve(
                vector.BaseRate ?? throw new InvalidOperationException($"Ca {vector.Id}: nền APPROVED thiếu mức."), ReasonCodes.TierDeposit, [StubReason]),
            DecisionStatus.NEED_APPROVAL => StrategyDecision.RequireApproval(ReasonCodes.NoShowHistoryReview, [StubReason]),
            _ => StrategyDecision.Reject(DefaultDecisionStrategy.RepeatedPaymentExpiryReasonCode, [StubReason]),
        }),
        _ => throw new InvalidOperationException($"Ca {vector.Id}: nguồn nền lạ '{vector.BaseSource}'."),
    };

    /// <summary>Nền giả luôn trả <paramref name="decision"/>.</summary>
    public static DelegateStrategy Stub(StrategyDecision decision) => new((_, _, _) => Task.FromResult(decision));

    /// <summary>Strategy <c>RiskAdjusted</c> của ca với nền <paramref name="baseStrategy"/> (mặc định: <see cref="Base"/>) và ngưỡng của Default appsettings.</summary>
    public static RiskAdjustedDecisionStrategy Create(RiskVector vector, IReservationDecisionStrategy? baseStrategy = null) =>
        new(Options(vector.Table, vector.HalfLifeDays), baseStrategy ?? Base(vector),
            AppsettingsDefaultOptions.NoShowReviewThreshold, AppsettingsDefaultOptions.PaymentExpiryRejectThreshold);

    /// <summary>Strategy <c>RiskAdjusted</c> trên bảng <paramref name="tableId"/> với nền cho trước.</summary>
    public static RiskAdjustedDecisionStrategy Create(string tableId, IReservationDecisionStrategy baseStrategy) =>
        new(Options(tableId), baseStrategy, AppsettingsDefaultOptions.NoShowReviewThreshold, AppsettingsDefaultOptions.PaymentExpiryRejectThreshold);

    /// <summary>Đơn của ca; <paramref name="history"/> thay lịch sử của ca khi cần (chạy lại Z, thêm ngày đến chơi gần nhất).</summary>
    public static Reservation Reservation(RiskVector vector, CustomerHistory? history = null)
    {
        var customerHistory = history ?? vector.History;
        var customer = vector.Guest
            ? DomainTestData.CreateGuest(customerHistory)
            : DomainTestData.CreateMember(vector.Tier, customerHistory);
        var item = DomainTestData.CreateItem(vector.RequestedAt.AddMinutes(vector.LeadMinutes));
        return DomainTestData.CreateReservation(items: [item], customer: customer, totalPrice: vector.TotalPrice, currency: vector.Currency);
    }

    /// <summary>Lịch sử của ca với số lần chơi đủ đổi thành <paramref name="completed"/> (giữ nguyên sự kiện: tuổi các sự kiện đã có không đổi).</summary>
    public static CustomerHistory WithCompleted(CustomerHistory history, int completed) =>
        new(completed, history.NoShowCount, history.CancelledCount, history.LateCancelledCount, history.PaymentExpiredCount, history.LastCompletedAt,
            history.Events);
}
