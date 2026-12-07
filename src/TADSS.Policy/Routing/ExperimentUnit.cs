namespace TADSS.Policy.Routing;

/// <summary>Đơn vị chia nhánh của thí nghiệm.</summary>
public enum ExperimentUnit
{
    /// <summary>Theo khách: mọi đơn của cùng khách vào cùng nhánh; khách vãng lai (không mã) chia theo mã đơn.</summary>
    Customer = 0,

    /// <summary>Theo mã đơn.</summary>
    Reservation = 1
}
