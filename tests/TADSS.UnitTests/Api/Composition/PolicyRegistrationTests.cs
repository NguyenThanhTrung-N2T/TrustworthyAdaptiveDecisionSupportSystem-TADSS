using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TADSS.Application.Abstractions.Policies;
using TADSS.Application.Policies;
using TADSS.Infrastructure.Policies;
using TADSS.Runtime.Api.Composition;
using TADSS.UnitTests.TestData;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.UnitTests.Api.Composition;

/// <summary>
/// UT-16: <c>AddPolicies</c> chỉ đăng ký bộ đọc, bộ nạp và worker nạp nóng khi <c>Tadss:Policies:Enabled</c> bật; cả hai trạng thái cờ đều qua <c>ValidateOnBuild</c> và
/// <c>ValidateScopes</c> (bộ nạp là singleton không được giữ kho chính sách scoped; <c>ShadowDispatcher</c> và <c>DecisionPathWarmup</c> vẫn resolve được).
/// </summary>
public class PolicyRegistrationTests
{
    private static ServiceCollection Services(bool? enabled, out IConfiguration configuration)
    {
        var values = new List<KeyValuePair<string, string?>> { TestConnectionStrings.Pair };
        if (enabled is { } flag)
        {
            values.Add(new("Tadss:Policies:Enabled", flag ? "true" : "false"));
        }

        configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var environment = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Production" }).Environment;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(environment);
        services.AddRuntimeCore(configuration);
        return services;
    }

    [Theory]
    [Trait("CatalogId", "UT-16")]
    [InlineData(null)]
    [InlineData(false)]
    public void AddPolicies_Disabled_RegistersNothingExtraAndGraphValidates(bool? enabled)
    {
        var services = Services(enabled, out var configuration);

        services.AddPolicies(configuration);

        services.Should().NotContain(descriptor => descriptor.ServiceType == typeof(IPolicySourceReader) || descriptor.ServiceType == typeof(PolicySnapshotLoader));
        services.Should().NotContain(descriptor => descriptor.ImplementationType == typeof(PolicyDirectoryWatcherService));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        provider.GetService<PolicySnapshotLoader>().Should().BeNull();
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void AddPolicies_Enabled_RegistersReaderLoaderAndWatcherAndGraphValidates()
    {
        var services = Services(true, out var configuration);

        services.AddPolicies(configuration);

        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IPolicySourceReader) && descriptor.ImplementationType == typeof(FilePolicySourceReader));
        services.Should().ContainSingle(descriptor => descriptor.ServiceType == typeof(IHostedService) && descriptor.ImplementationType == typeof(PolicyDirectoryWatcherService));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        provider.GetRequiredService<PolicySnapshotLoader>().Should().BeSameAs(provider.GetRequiredService<PolicySnapshotLoader>());
        provider.GetServices<IHostedService>().Should().ContainSingle(service => service is PolicyDirectoryWatcherService);
    }
}
