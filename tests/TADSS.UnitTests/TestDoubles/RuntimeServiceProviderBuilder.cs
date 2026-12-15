using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using TADSS.Application;
using TADSS.Infrastructure;
using TADSS.Runtime.Api.Composition;
using TADSS.UnitTests.TestData;

namespace TADSS.UnitTests.TestDoubles;

/// <summary>
/// Gói đồ thị DI lõi của runtime như composition root dựng (<c>AddApplication</c> → <c>AddInfrastructure</c> →
/// <c>AddStrategies</c>) để test dựng nhanh một service provider thật. Không gồm <c>AddPresentation</c> (HTTP/Swagger).
/// </summary>
internal static class RuntimeServiceProviderBuilder
{
    /// <summary>
    /// Đăng ký ba lớp lõi theo đúng thứ tự của <c>Program.cs</c>. Caller phải cấp chuỗi kết nối
    /// (xem <c>TestConnectionStrings</c>) vì health check PostgreSQL cần nó. <paramref name="environmentName"/> là môi trường
    /// của host giả lập (mặc định <c>Production</c>, không bao giờ bọc decorator tiêm lỗi). Cấu hình của test không có section
    /// <c>Tadss:Strategies:RiskAdjusted</c> thì phần đăng ký strategy được ghép thêm <see cref="RiskAdjustedTestTable"/> ở dưới (cấu hình của
    /// test vẫn thắng), vì RiskAdjusted không có bảng mặc định; test kiểm "thiếu section ⇒ không khởi động" gọi
    /// <c>StrategyRegistrations.CreateRiskAdjusted</c> trực tiếp. Application / Infrastructure vẫn nhận nguyên cấu hình của test
    /// (lớp ghép bỏ qua giá trị rỗng nên không được dùng cho options có kiểm giá trị rỗng).
    /// </summary>
    public static IServiceCollection AddRuntimeCore(this IServiceCollection services, IConfiguration configuration, string environmentName = "Production")
    {
        // Như host thật: IConfiguration có trong DI (DatabaseOptions đọc chuỗi kết nối từ cấu hình cuối cùng)
        services.TryAddSingleton(configuration);
        var environment = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = environmentName }).Environment;
        return services
            .AddApplication(configuration)
            .AddInfrastructure(configuration)
            .AddStrategies(WithRiskAdjustedTable(configuration), environment);
    }

    // Ghép bằng AddConfiguration: đọc trực tiếp cấu hình gốc nên test đổi cấu hình lúc chạy vẫn có hiệu lực
    private static IConfiguration WithRiskAdjustedTable(IConfiguration configuration)
    {
        if (configuration.GetSection(StrategyRegistrations.RiskAdjustedSectionName).Exists())
        {
            return configuration;
        }

        return new ConfigurationBuilder()
            .AddInMemoryCollection(RiskAdjustedTestTable.Settings)
            .AddConfiguration(configuration, shouldDisposeConfiguration: false)
            .Build();
    }
}
