using Shared.DecisionContractSDK.Domain;
using TADSS.Application.Strategies;
using TADSS.Strategies.Default;
using TADSS.Strategies.MockAlternative;
using TADSS.Strategies.RiskAdjusted;

namespace TADSS.Runtime.Api.Composition;

/// <summary>
/// Dựng các strategy từ cấu hình (spec 4.2.2): bind tham số từ <c>Tadss:Strategies:{Default|MockAlternative|RiskAdjusted}</c>,
/// kiểm tra bằng <c>Validate()</c> của options và tính <c>optionsFingerprint</c> (gồm cả lịch cao điểm, B-08).
/// Thiếu section của Default / MockAlternative thì dùng giá trị mặc định của options; RiskAdjusted không có bảng mặc định nên thiếu
/// section là lỗi. Tham số sai ném <see cref="InvalidOperationException"/> nêu tên section nên ứng dụng không khởi động. Tham số đổi phải khởi động lại.
/// </summary>
public static class StrategyRegistrations
{
    /// <summary>
    /// Section cấu hình của <see cref="DefaultDecisionStrategy"/>.
    /// </summary>
    public const string DefaultSectionName = "Tadss:Strategies:Default";

    /// <summary>
    /// Section cấu hình của <see cref="MockAlternativeDecisionStrategy"/>.
    /// </summary>
    public const string MockAlternativeSectionName = "Tadss:Strategies:MockAlternative";

    /// <summary>
    /// Section cấu hình của <see cref="RiskAdjustedDecisionStrategy"/>.
    /// </summary>
    public const string RiskAdjustedSectionName = "Tadss:Strategies:RiskAdjusted";

    /// <summary>
    /// Dựng <see cref="DefaultDecisionStrategy"/> cùng fingerprint.
    /// </summary>
    /// <param name="configuration">Cấu hình ứng dụng.</param>
    /// <param name="calendar">Lịch cao điểm đưa cho mọi strategy.</param>
    /// <exception cref="InvalidOperationException">Section <see cref="DefaultSectionName"/> không bind được hoặc không hợp lệ.</exception>
    public static RegisteredStrategy CreateDefault(IConfiguration configuration, BranchCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(calendar);

        var options = BindDefault(configuration);

        // Danh sách tham số và thứ tự khai báo tường minh: thêm/bớt tham số của strategy phải sửa ở đây
        var fingerprint = new OptionsFingerprintBuilder();
        fingerprint.Add(nameof(options.HighValueThreshold), options.HighValueThreshold);
        fingerprint.Add(nameof(options.NoShowReviewThreshold), options.NoShowReviewThreshold);
        fingerprint.Add(nameof(options.PaymentExpiryRejectThreshold), options.PaymentExpiryRejectThreshold);
        fingerprint.Add(nameof(options.StandardDepositRate), options.StandardDepositRate);
        fingerprint.Add(nameof(options.SilverDepositRate), options.SilverDepositRate);
        fingerprint.Add(nameof(options.GoldDepositRate), options.GoldDepositRate);
        fingerprint.Add(nameof(options.PremiumDepositRate), options.PremiumDepositRate);
        fingerprint.Add(nameof(options.CacheTtlMinutes), options.CacheTtlMinutes);
        fingerprint.Add(nameof(options.OffPeakDiscountEnabled), options.OffPeakDiscountEnabled ? "true" : "false");
        fingerprint.Add(nameof(options.OffPeakDiscountRate), options.OffPeakDiscountRate);
        // Thứ tự khai báo hạng không đổi hành vi nên không được đổi fingerprint
        fingerprint.Add(nameof(options.OffPeakDiscountTiers), string.Join(',', options.OffPeakDiscountTiers.Order()));
        fingerprint.Add(nameof(options.OffPeakDiscountMaxNoShowCount), options.OffPeakDiscountMaxNoShowCount);
        fingerprint.Add(nameof(options.OffPeakDiscountMaxPaymentExpiredCount), options.OffPeakDiscountMaxPaymentExpiredCount);
        fingerprint.AddCalendar(calendar);

        // Cùng một fingerprint cho khóa cache và cho lý do của quyết định được giảm cọc (truy vết cấu hình đã dùng)
        var optionsFingerprint = fingerprint.Build();
        return new RegisteredStrategy(new DefaultDecisionStrategy(options, optionsFingerprint), optionsFingerprint);
    }

    /// <summary>
    /// Dựng <see cref="MockAlternativeDecisionStrategy"/> cùng fingerprint.
    /// </summary>
    /// <param name="configuration">Cấu hình ứng dụng.</param>
    /// <param name="calendar">Lịch cao điểm đưa cho mọi strategy.</param>
    /// <exception cref="InvalidOperationException">Section <see cref="MockAlternativeSectionName"/> không bind được hoặc không hợp lệ.</exception>
    public static RegisteredStrategy CreateMockAlternative(IConfiguration configuration, BranchCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(calendar);

        var options = Bind<MockAlternativeStrategyOptions>(configuration, MockAlternativeSectionName, o => o.Validate());

        var fingerprint = new OptionsFingerprintBuilder();
        fingerprint.Add(nameof(options.HighValueThreshold), options.HighValueThreshold);
        fingerprint.Add(nameof(options.PeakDepositRate), options.PeakDepositRate);
        fingerprint.Add(nameof(options.OffPeakDepositRate), options.OffPeakDepositRate);
        fingerprint.Add(nameof(options.CacheTtlMinutes), options.CacheTtlMinutes);
        fingerprint.AddCalendar(calendar);

        return new RegisteredStrategy(new MockAlternativeDecisionStrategy(options), fingerprint.Build());
    }

    /// <summary>
    /// Dựng <see cref="RiskAdjustedDecisionStrategy"/> cùng fingerprint. Strategy nền là một bản Default <b>riêng</b> dựng bằng
    /// <see cref="CreateDefault"/> (không lấy từ registry để tránh vòng phụ thuộc, không bọc decorator tiêm lỗi: decorator bọc chính
    /// RiskAdjusted khi bật); hai ngưỡng của nền đọc từ cùng section <see cref="DefaultSectionName"/> nên dòng "còn bao nhiêu lần nữa"
    /// không lệch luật của nền. Fingerprint gồm tham số ánh xạ, nửa đời <c>HalfLifeDays</c>, bảng đang dùng (id + SHA-256 nội dung, chỉ bảng đang dùng vì bảng
    /// khác không ảnh hưởng quyết định), fingerprint của nền và lịch cao điểm. Strategy không cache.
    /// </summary>
    /// <param name="configuration">Cấu hình ứng dụng.</param>
    /// <param name="calendar">Lịch cao điểm đưa cho mọi strategy.</param>
    /// <exception cref="InvalidOperationException">Section <see cref="RiskAdjustedSectionName"/> (hoặc <see cref="DefaultSectionName"/>) thiếu, không bind được hoặc không hợp lệ.</exception>
    public static RegisteredStrategy CreateRiskAdjusted(IConfiguration configuration, BranchCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(calendar);

        var options = Bind<RiskAdjustedStrategyOptions>(configuration, RiskAdjustedSectionName, o => o.Validate());
        var baseStrategy = CreateDefault(configuration, calendar);
        var baseOptions = BindDefault(configuration);
        var strategy = new RiskAdjustedDecisionStrategy(
            options, baseStrategy.Strategy, baseOptions.NoShowReviewThreshold, baseOptions.PaymentExpiryRejectThreshold);

        var fingerprint = new OptionsFingerprintBuilder();
        fingerprint.Add(nameof(options.PLo), options.PLo);
        fingerprint.Add(nameof(options.PHi), options.PHi);
        fingerprint.Add(nameof(options.RLo), options.RLo);
        fingerprint.Add(nameof(options.RHi), options.RHi);
        fingerprint.Add(nameof(options.M), options.M);
        fingerprint.Add(nameof(options.MCustomer), options.MCustomer);
        fingerprint.Add(nameof(options.HalfLifeDays), options.HalfLifeDays);
        // Id theo khóa thật của bảng (ActiveTable không phân biệt hoa thường); SHA-256 phủ tiền tệ, bộ đếm và mọi ô của bảng
        fingerprint.Add(nameof(options.ActiveTable), strategy.Table.Id);
        fingerprint.Add("TableSha256", strategy.Table.ContentSha256);
        fingerprint.Add("Base", baseStrategy.OptionsFingerprint);
        fingerprint.AddCalendar(calendar);

        return new RegisteredStrategy(strategy, fingerprint.Build());
    }

    private static DefaultStrategyOptions BindDefault(IConfiguration configuration) =>
        Bind<DefaultStrategyOptions>(configuration, DefaultSectionName, o => o.Validate());

    /// <summary>
    /// Bind một section vào options (thiếu section thì dùng mặc định của POCO) rồi kiểm tra; mọi lỗi được bọc lại kèm
    /// tên section. Binder của .NET đọc số theo culture bất biến. Khóa lạ (gõ sai tên tham số) là lỗi, không bị bỏ qua âm thầm:
    /// gõ sai tên khóa bật một chính sách mà ứng dụng vẫn chạy với chính sách tắt thì người vận hành không biết cấu hình chưa có hiệu lực.
    /// </summary>
    private static TOptions Bind<TOptions>(IConfiguration configuration, string sectionName, Action<TOptions> validate)
        where TOptions : class, new()
    {
        try
        {
            var options = configuration.GetSection(sectionName).Get<TOptions>(binder => binder.ErrorOnUnknownConfiguration = true) ?? new TOptions();
            validate(options);
            return options;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            throw new InvalidOperationException($"Cấu hình '{sectionName}' không hợp lệ: {ex.Message}", ex);
        }
    }
}
