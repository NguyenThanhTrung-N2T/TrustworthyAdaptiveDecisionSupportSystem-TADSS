namespace TADSS.Policy.Facts;

/// <summary>
/// Danh mục trường cố định mà file chính sách được tham chiếu (spec 6D-A Task 2), khớp các trường của contract v2.
/// File chính sách không tự định nghĩa trường mới; ngoài danh mục chỉ có <c>metadata.&lt;khóa&gt;</c> do manifest khai báo kiểu.
/// </summary>
public static class FieldCatalog
{
    /// <summary>Tiền tố của trường metadata (<c>metadata.&lt;khóa&gt;</c>).</summary>
    public const string MetadataPrefix = "metadata.";

    /// <summary>Tổng tiền đơn.</summary>
    public const string TotalPrice = "totalPrice";

    /// <summary>Mã tiền tệ.</summary>
    public const string Currency = "currency";

    /// <summary>Kênh đặt (<c>ONLINE</c>, <c>WALK_IN</c>).</summary>
    public const string Channel = "channel";

    /// <summary>Số lượt sân trong đơn.</summary>
    public const string ItemCount = "itemCount";

    /// <summary>Khách vãng lai.</summary>
    public const string CustomerIsGuest = "customer.isGuest";

    /// <summary>Hạng thành viên.</summary>
    public const string CustomerTier = "customer.tier";

    /// <summary>Số đơn đã hoàn tất (0 khi không có lịch sử).</summary>
    public const string HistoryCompletedCount = "customer.history.completedCount";

    /// <summary>Số lần không đến (0 khi không có lịch sử).</summary>
    public const string HistoryNoShowCount = "customer.history.noShowCount";

    /// <summary>Số lần tự hủy được hoàn đủ (0 khi không có lịch sử).</summary>
    public const string HistoryCancelledCount = "customer.history.cancelledCount";

    /// <summary>Số lần hủy muộn (0 khi không có lịch sử).</summary>
    public const string HistoryLateCancelledCount = "customer.history.lateCancelledCount";

    /// <summary>Số lần hết hạn thanh toán (0 khi không có lịch sử).</summary>
    public const string HistoryPaymentExpiredCount = "customer.history.paymentExpiredCount";

    /// <summary>Request có gửi lịch sử khách.</summary>
    public const string HistoryExists = "customer.history.exists";

    /// <summary>Giờ bắt đầu sớm nhất theo giờ chi nhánh (0–23).</summary>
    public const string LocalHour = "localHour";

    /// <summary>Thứ của giờ bắt đầu sớm nhất theo giờ chi nhánh (<c>MONDAY</c>…<c>SUNDAY</c>).</summary>
    public const string DayOfWeek = "dayOfWeek";

    /// <summary>Đơn rơi vào giờ cao điểm theo lịch chi nhánh.</summary>
    public const string IsPeak = "isPeak";

    /// <summary>Số giờ từ lúc đặt tới giờ bắt đầu sớm nhất (làm tròn 2 chữ số).</summary>
    public const string LeadTimeHours = "leadTimeHours";

    /// <summary>Số phút từ giờ bắt đầu sớm nhất tới giờ kết thúc muộn nhất.</summary>
    public const string DurationMinutes = "durationMinutes";

    /// <summary>Tỷ lệ lấp đầy do BE gửi (null khi không gửi).</summary>
    public const string DemandOccupancyRate = "demand.occupancyRate";

    /// <summary>Số người chờ do BE gửi (null khi không gửi).</summary>
    public const string DemandWaitlistCount = "demand.waitlistCount";

    /// <summary>Mọi trường cố định và kiểu của chúng.</summary>
    public static IReadOnlyDictionary<string, FieldType> Fields { get; } = new Dictionary<string, FieldType>(StringComparer.Ordinal)
    {
        [TotalPrice] = FieldType.Number,
        [Currency] = FieldType.Text,
        [Channel] = FieldType.Text,
        [ItemCount] = FieldType.Number,
        [CustomerIsGuest] = FieldType.Bool,
        [CustomerTier] = FieldType.Text,
        [HistoryCompletedCount] = FieldType.Number,
        [HistoryNoShowCount] = FieldType.Number,
        [HistoryCancelledCount] = FieldType.Number,
        [HistoryLateCancelledCount] = FieldType.Number,
        [HistoryPaymentExpiredCount] = FieldType.Number,
        [HistoryExists] = FieldType.Bool,
        [LocalHour] = FieldType.Number,
        [DayOfWeek] = FieldType.Text,
        [IsPeak] = FieldType.Bool,
        [LeadTimeHours] = FieldType.Number,
        [DurationMinutes] = FieldType.Number,
        [DemandOccupancyRate] = FieldType.Number,
        [DemandWaitlistCount] = FieldType.Number
    };

    /// <summary>Tập giá trị hợp lệ của các trường chuỗi dạng enum; bộ kiểm từ chối hằng ngoài tập.</summary>
    public static IReadOnlyDictionary<string, IReadOnlySet<string>> EnumValues { get; } =
        new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal)
        {
            [Channel] = Names<Shared.DecisionContractSDK.Enums.Channel>(),
            [CustomerTier] = Names<Shared.DecisionContractSDK.Enums.CustomerTier>(),
            [DayOfWeek] = Enum.GetNames<System.DayOfWeek>().Select(name => name.ToUpperInvariant()).ToHashSet(StringComparer.Ordinal)
        };

    /// <summary>Tra kiểu của một đường dẫn trường: trường cố định, hoặc <c>metadata.&lt;khóa&gt;</c> có khai báo.</summary>
    /// <param name="path">Đường dẫn trường.</param>
    /// <param name="metadataKeys">Khóa metadata được khai báo và kiểu của chúng.</param>
    /// <param name="type">Kiểu của trường khi tìm thấy.</param>
    public static bool TryGet(string path, IReadOnlyDictionary<string, FieldType> metadataKeys, out FieldType type)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(metadataKeys);

        if (Fields.TryGetValue(path, out type))
        {
            return true;
        }

        if (path.StartsWith(MetadataPrefix, StringComparison.Ordinal)
            && metadataKeys.TryGetValue(path[MetadataPrefix.Length..], out type))
        {
            return true;
        }

        type = default;
        return false;
    }

    private static IReadOnlySet<string> Names<TEnum>() where TEnum : struct, Enum =>
        Enum.GetNames<TEnum>().ToHashSet(StringComparer.Ordinal);
}
