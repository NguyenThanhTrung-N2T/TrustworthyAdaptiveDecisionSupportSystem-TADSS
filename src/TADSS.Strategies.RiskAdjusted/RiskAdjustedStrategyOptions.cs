namespace TADSS.Strategies.RiskAdjusted;

/// <summary>
/// Tham số của <see cref="RiskAdjustedDecisionStrategy"/> 1.0.0, runtime bind từ <c>Tadss:Strategies:RiskAdjusted</c>: tham số ánh xạ
/// rủi ro → tỷ lệ cọc, nửa đời suy giảm theo thời gian và các bảng rủi ro học offline. Mọi bảng đóng băng trong <c>appsettings.json</c> của image; deploy chỉ chọn bảng
/// bằng <see cref="ActiveTable"/>. Giá trị mặc định của tham số ánh xạ là bộ khởi điểm của plan (chọn lại khi đánh giá); không có bảng
/// mặc định nên thiếu cấu hình bảng là lỗi. Không có <c>CacheTtlMinutes</c>: strategy không bao giờ cache (quyết định phụ thuộc
/// <c>requestedAt</c> qua ô đặt trước, mà khóa cache bỏ trường này).
/// </summary>
public sealed class RiskAdjustedStrategyOptions
{
    /// <summary>Số chữ số thập phân tối đa của tỷ lệ cọc (khớp giới hạn của runtime khi ghép response, C-09).</summary>
    internal const int MaxRateDecimals = 4;

    /// <summary>Id bảng đang dùng (khóa trong <see cref="Tables"/>, không phân biệt hoa thường).</summary>
    public string ActiveTable { get; init; } = string.Empty;

    /// <summary>Rủi ro ước lượng từ mức này trở xuống thì tỷ lệ theo rủi ro bằng <see cref="RLo"/> (trong [0, 1], &lt; <see cref="PHi"/>).</summary>
    public decimal PLo { get; init; } = 0.10m;

    /// <summary>Rủi ro ước lượng từ mức này trở lên thì tỷ lệ theo rủi ro bằng <see cref="RHi"/> (trong [0, 1]).</summary>
    public decimal PHi { get; init; } = 0.40m;

    /// <summary>Tỷ lệ cọc theo rủi ro thấp nhất (trong [0, 1], ≤ <see cref="RHi"/>, tối đa 4 chữ số thập phân).</summary>
    public decimal RLo { get; init; } = 0.2m;

    /// <summary>Tỷ lệ cọc theo rủi ro cao nhất (trong [0, 1], tối đa 4 chữ số thập phân).</summary>
    public decimal RHi { get; init; } = 0.8m;

    /// <summary>Độ mạnh kéo p̂ của ô đặt trước về p̂ của ô gốc (số đơn ảo, &gt; 0).</summary>
    public decimal M { get; init; } = 20m;

    /// <summary>Độ mạnh kéo p̂ của khách về p̂ của ô đặt trước (số đơn ảo, &gt; 0): khách ít đơn được tính gần mức chung.</summary>
    public decimal MCustomer { get; init; } = 5m;

    /// <summary>
    /// Nửa đời (ngày, &gt; 0) của suy giảm theo thời gian (contract v3, P6-86): mỗi sự kiện thiệt hại trong <c>history.events</c> có trọng số
    /// <c>0,5^(tuổi / HalfLifeDays)</c>; <c>n</c> không suy giảm. Request không có sự kiện tính như không suy giảm.
    /// </summary>
    public int HalfLifeDays { get; init; } = 180;

    /// <summary>Các bảng rủi ro theo id (ít nhất một bảng; mọi bảng đều được kiểm, kể cả bảng không dùng).</summary>
    public Dictionary<string, RiskTableOptions> Tables { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Bảng đang dùng (theo <see cref="ActiveTable"/>); gọi sau <see cref="Validate"/>.</summary>
    /// <exception cref="ArgumentException">Khi <see cref="ActiveTable"/> không có trong <see cref="Tables"/>.</exception>
    public KeyValuePair<string, RiskTableOptions> ResolveActiveTable()
    {
        var matches = Tables?.Where(pair => string.Equals(pair.Key, ActiveTable, StringComparison.OrdinalIgnoreCase)).ToList() ?? [];
        return matches.Count == 1
            ? matches[0]
            : throw new ArgumentException($"ActiveTable '{ActiveTable}' không có trong Tables.", nameof(ActiveTable));
    }

    /// <summary>Kiểm tra tham số và mọi bảng; ném <see cref="ArgumentException"/> khi không hợp lệ.</summary>
    public void Validate()
    {
        foreach (var (name, value) in new[] { (nameof(PLo), PLo), (nameof(PHi), PHi) })
        {
            if (value is < 0m or > 1m)
            {
                throw new ArgumentException($"{name} phải trong [0, 1].", name);
            }
        }

        if (PLo >= PHi)
        {
            throw new ArgumentException("PLo phải nhỏ hơn PHi.", nameof(PLo));
        }

        foreach (var (name, rate) in new[] { (nameof(RLo), RLo), (nameof(RHi), RHi) })
        {
            if (rate is < 0m or > 1m)
            {
                throw new ArgumentException($"{name} phải trong [0, 1].", name);
            }

            if (decimal.Round(rate, MaxRateDecimals) != rate)
            {
                throw new ArgumentException($"{name} không được có quá {MaxRateDecimals} chữ số thập phân.", name);
            }
        }

        if (RLo > RHi)
        {
            throw new ArgumentException("RLo phải ≤ RHi.", nameof(RLo));
        }

        if (M <= 0m || MCustomer <= 0m)
        {
            throw new ArgumentException("M và MCustomer phải > 0.", M <= 0m ? nameof(M) : nameof(MCustomer));
        }

        if (HalfLifeDays <= 0)
        {
            throw new ArgumentException("HalfLifeDays phải > 0.", nameof(HalfLifeDays));
        }

        ValidateTables();
    }

    private void ValidateTables()
    {
        if (Tables is null || Tables.Count == 0)
        {
            throw new ArgumentException("Tables phải có ít nhất một bảng.", nameof(Tables));
        }

        if (Tables.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != Tables.Count)
        {
            throw new ArgumentException("Tables có hai bảng trùng id (không phân biệt hoa thường).", nameof(Tables));
        }

        foreach (var (id, table) in Tables)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Id bảng trong Tables không được rỗng.", nameof(Tables));
            }

            if (table is null)
            {
                throw new ArgumentException($"Tables:{id} bị thiếu nội dung.", nameof(Tables));
            }

            table.Validate(id);
        }

        if (string.IsNullOrWhiteSpace(ActiveTable))
        {
            throw new ArgumentException("ActiveTable không được rỗng.", nameof(ActiveTable));
        }

        ResolveActiveTable();
    }
}
