using TADSS.Application.Abstractions.Policies;
using TADSS.Application.Options;
using TADSS.Application.Policies;
using TADSS.Infrastructure.Policies;

namespace TADSS.Runtime.Api.Composition;

/// <summary>
/// Đăng ký engine chính sách (Epic 6D, K7), chỉ khi <c>Tadss:Policies:Enabled</c> bật: bộ đọc thư mục, bộ nạp snapshot (<see cref="PolicySnapshotLoader"/>) và worker
/// nạp nóng. Tắt thì không đăng ký gì thêm, runtime chạy hai strategy C# theo <c>Tadss:Routing</c> như trước. Kho chính sách (<c>IPolicySetStore</c>) do
/// <c>AddInfrastructure</c> đăng ký sẵn; <see cref="StartupTasks"/> chạy lần nạp đầu trước khi nhận request.
/// </summary>
public static class PolicyServiceCollectionExtensions
{
    /// <summary>
    /// Đọc cờ <c>Tadss:Policies:Enabled</c> NGAY LÚC ĐĂNG KÝ (cấu hình cuối cùng của host lúc đó) rồi đăng ký bộ đọc, bộ nạp và worker khi bật.
    /// Bộ nạp không được đăng ký ở <c>AddApplication</c> vì nó là singleton cần <see cref="IPolicySourceReader"/>, mà bộ đọc thuộc Infrastructure.
    /// </summary>
    /// <param name="services">Tập đăng ký DI.</param>
    /// <param name="configuration">Cấu hình của host.</param>
    public static IServiceCollection AddPolicies(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        if (!configuration.GetValue<bool>($"{PolicyOptions.SectionName}:{nameof(PolicyOptions.Enabled)}"))
        {
            return services;
        }

        services.AddSingleton<IPolicySourceReader, FilePolicySourceReader>();
        services.AddSingleton<PolicySnapshotLoader>();
        services.AddHostedService<PolicyDirectoryWatcherService>();
        return services;
    }
}
