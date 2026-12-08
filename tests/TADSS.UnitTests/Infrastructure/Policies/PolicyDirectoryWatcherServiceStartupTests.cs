using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TADSS.Application.Policies;
using TADSS.Infrastructure.Policies;
using TADSS.UnitTests.TestDoubles;
using Xunit;

namespace TADSS.UnitTests.Infrastructure.Policies;

/// <summary>
/// UT-16: hai tình huống lúc <see cref="PolicyDirectoryWatcherService"/> khởi động mà bộ test chính (thư mục có sẵn) không gặp:
/// thư mục chính sách chưa tồn tại (gắn volume muộn) thì bộ theo dõi thư mục cha dựng bộ theo dõi chính khi nó xuất hiện;
/// lỗi bất ngờ lúc dựng thì chỉ log lỗi, worker kết thúc êm, host không dừng.
/// </summary>
public sealed class PolicyDirectoryWatcherServiceStartupTests : IDisposable
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "tadss-watch-start-" + Guid.NewGuid().ToString("N"));
    private int _loads;

    public PolicyDirectoryWatcherServiceStartupTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    private PolicyDirectoryWatcherService Create(string directory, ILogger<PolicyDirectoryWatcherService> logger) => new(
        _ =>
        {
            Interlocked.Increment(ref _loads);
            return Task.FromResult(PolicyReloadOutcome.Unchanged);
        },
        debounceMs: 100,
        directory,
        TimeProvider.System,
        logger);

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task DirectoryMissingAtStart_IsWatchedOnceCreated()
    {
        var directory = Path.Combine(_root, "policies");
        using var service = Create(directory, NullLogger<PolicyDirectoryWatcherService>.Instance);
        await service.StartAsync(CancellationToken.None);
        try
        {
            await WaitForAsync(() => Volatile.Read(ref _loads) >= 1, "lần nạp đầu khi khởi động");
            await Task.Delay(500);
            var beforeCreate = Volatile.Read(ref _loads);

            Directory.CreateDirectory(directory);
            await WaitForAsync(() => Volatile.Read(ref _loads) > beforeCreate, "nạp lại khi thư mục xuất hiện");
            await Task.Delay(500);
            var afterCreate = Volatile.Read(ref _loads);

            await File.WriteAllTextAsync(Path.Combine(directory, "a.json"), "{}");

            await WaitForAsync(() => Volatile.Read(ref _loads) > afterCreate, "bộ theo dõi dựng sau phải bắt được file mới");
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task UnexpectedSetupFailure_IsLoggedAndWorkerEndsWithoutFault()
    {
        var directory = Path.Combine(_root, "policies");
        Directory.CreateDirectory(directory);
        var logger = new ThrowingLogger<PolicyDirectoryWatcherService>(LogLevel.Information);
        using var service = Create(directory, logger);

        await service.StartAsync(CancellationToken.None);

        var execution = service.ExecuteTask ?? throw new InvalidOperationException("Worker chưa chạy.");
        await execution.WaitAsync(Deadline);
        execution.IsCompletedSuccessfully.Should().BeTrue("lỗi dựng bộ theo dõi không được làm hỏng host");
        logger.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Error)
            .Which.Message.Should().Contain(nameof(InvalidOperationException));
        await service.StopAsync(CancellationToken.None);
    }

    private static async Task WaitForAsync(Func<bool> condition, string what)
    {
        var until = DateTime.UtcNow + Deadline;
        while (!condition())
        {
            if (DateTime.UtcNow > until)
            {
                throw new TimeoutException($"Không thấy {what} trong {Deadline.TotalSeconds:0} giây.");
            }

            await Task.Delay(20).ConfigureAwait(false);
        }
    }
}
