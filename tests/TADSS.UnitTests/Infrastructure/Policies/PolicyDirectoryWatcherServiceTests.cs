using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using TADSS.Application.Policies;
using TADSS.Infrastructure.Policies;
using Xunit;

namespace TADSS.UnitTests.Infrastructure.Policies;

/// <summary>
/// UT-16: <see cref="PolicyDirectoryWatcherService"/> trên hệ thống file thật (thư mục tạm, hẹn giờ thật 100 ms, bộ nạp giả đếm lần gọi; chờ có hạn chót, không ngủ cố định):
/// ghi, ghi file tạm rồi đổi tên đè, xóa file <c>.json</c> đều nạp lại; file không phải <c>.json</c> thì không; chuỗi ghi liên tiếp gộp lại; lỗi của bộ nạp không dừng worker;
/// thư mục bị xóa rồi tạo lại vẫn được theo dõi tiếp; bộ theo dõi báo lỗi thì nạp lại và dựng lại (sau khi dừng thì bỏ qua).
/// </summary>
public sealed class PolicyDirectoryWatcherServiceTests : IAsyncLifetime
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "tadss-watch-" + Guid.NewGuid().ToString("N"));
    private readonly string _directory;
    private int _loads;
    private Func<Task<PolicyReloadOutcome>> _behaviour = () => Task.FromResult(PolicyReloadOutcome.Unchanged);
    private PolicyDirectoryWatcherService? _service;

    public PolicyDirectoryWatcherServiceTests()
    {
        _directory = Path.Combine(_root, "policies");
        Directory.CreateDirectory(_directory);
    }

    public async Task InitializeAsync()
    {
        _service = new PolicyDirectoryWatcherService(
            _ =>
            {
                Interlocked.Increment(ref _loads);
                return _behaviour();
            },
            debounceMs: 100,
            _directory,
            TimeProvider.System,
            NullLogger<PolicyDirectoryWatcherService>.Instance);
        await _service.StartAsync(CancellationToken.None);
        await WaitForAsync(() => Volatile.Read(ref _loads) >= 1, "lần nạp đầu khi khởi động");
    }

    public async Task DisposeAsync()
    {
        if (_service is not null)
        {
            await _service.StopAsync(CancellationToken.None);
            _service.Dispose();
        }

        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task FileWritten_TriggersReload()
    {
        var before = Volatile.Read(ref _loads);

        await File.WriteAllTextAsync(Path.Combine(_directory, "a.json"), "{}");

        await WaitForAsync(() => Volatile.Read(ref _loads) > before, "nạp lại sau khi ghi file");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task TempFileRenamedOverExisting_TriggersReload()
    {
        var target = Path.Combine(_directory, "a.json");
        await File.WriteAllTextAsync(target, "{}");
        await WaitQuietAsync();
        var before = Volatile.Read(ref _loads);

        var temp = Path.Combine(_directory, "a.json.tmp");
        await File.WriteAllTextAsync(temp, "{\"v\":2}");
        File.Move(temp, target, overwrite: true);

        await WaitForAsync(() => Volatile.Read(ref _loads) > before, "nạp lại sau khi đổi tên file tạm đè lên");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task JsonFileDeleted_TriggersReload()
    {
        var target = Path.Combine(_directory, "a.json");
        await File.WriteAllTextAsync(target, "{}");
        await WaitQuietAsync();
        var before = Volatile.Read(ref _loads);

        File.Delete(target);

        await WaitForAsync(() => Volatile.Read(ref _loads) > before, "nạp lại sau khi xóa file");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task NonJsonFileWritten_DoesNotTriggerReload()
    {
        var before = Volatile.Read(ref _loads);

        await File.WriteAllTextAsync(Path.Combine(_directory, "notes.txt"), "x");
        await Task.Delay(600);

        Volatile.Read(ref _loads).Should().Be(before);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task BurstOfWrites_CollapsesIntoFewReloads()
    {
        await WaitQuietAsync();
        var before = Volatile.Read(ref _loads);

        for (var i = 0; i < 20; i++)
        {
            await File.WriteAllTextAsync(Path.Combine(_directory, "a.json"), "{\"i\":" + i + "}");
        }

        await WaitForAsync(() => Volatile.Read(ref _loads) > before, "nạp lại sau chuỗi ghi");
        await WaitQuietAsync();
        (Volatile.Read(ref _loads) - before).Should().BeLessThanOrEqualTo(3, "20 lần ghi liên tiếp gộp thành vài lần nạp, không phải 20");
    }

    /// <summary>Hai lần dựng lại chồng nhau (đổi tên thư mục cha và lỗi bộ theo dõi): bộ theo dõi bị thay phải được trả lại cho người gọi giải phóng, không bị ghi đè rồi rò.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void InstallDirectoryWatcher_ReplacingRunningWatcher_ReturnsDisplacedWatcherForDisposal()
    {
        using var replacement = new FileSystemWatcher(_directory);

        var displaced = _service!.InstallDirectoryWatcher(replacement);

        displaced.Should().NotBeNull("bộ theo dõi đang chạy bị thay phải được trả về để giải phóng");
        displaced.Should().NotBeSameAs(replacement);
        _service.InstallDirectoryWatcher(null).Should().BeSameAs(replacement, "lần thay kế tiếp trả đúng bộ vừa gắn");
        displaced!.Dispose();
    }

    /// <summary>Worker đã dừng: bộ theo dõi vừa dựng không được gắn, người gọi nhận lại chính nó để giải phóng.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task InstallDirectoryWatcher_AfterStop_ReturnsCreatedWatcherUnattached()
    {
        await _service!.StopAsync(CancellationToken.None);
        using var late = new FileSystemWatcher(_directory);

        _service.InstallDirectoryWatcher(late).Should().BeSameAs(late);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task LoaderThrows_WorkerKeepsRunningAndNextChangeReloads()
    {
        _behaviour = () => throw new InvalidOperationException("boom");
        var before = Volatile.Read(ref _loads);
        await File.WriteAllTextAsync(Path.Combine(_directory, "a.json"), "{}");
        await WaitForAsync(() => Volatile.Read(ref _loads) > before, "lần nạp lỗi");
        await WaitQuietAsync();
        _behaviour = () => Task.FromResult(PolicyReloadOutcome.Activated);
        var afterFailure = Volatile.Read(ref _loads);

        await File.WriteAllTextAsync(Path.Combine(_directory, "a.json"), "{\"v\":2}");

        await WaitForAsync(() => Volatile.Read(ref _loads) > afterFailure, "nạp lại sau lỗi");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task DirectoryDeletedAndRecreated_IsWatchedAgain()
    {
        await File.WriteAllTextAsync(Path.Combine(_directory, "a.json"), "{}");
        await WaitQuietAsync();
        var before = Volatile.Read(ref _loads);

        Directory.Delete(_directory, recursive: true);
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(Path.Combine(_directory, "a.json"), "{}");
        await WaitForAsync(() => Volatile.Read(ref _loads) > before, "nạp lại sau khi thư mục bị thay");
        await WaitQuietAsync();
        var afterReplace = Volatile.Read(ref _loads);

        await File.WriteAllTextAsync(Path.Combine(_directory, "a.json"), "{\"v\":2}");

        await WaitForAsync(() => Volatile.Read(ref _loads) > afterReplace, "bộ theo dõi dựng lại phải bắt được thay đổi tiếp theo");
    }

    /// <summary>
    /// Bộ theo dõi báo lỗi (tràn bộ đệm, có thể đã lỡ sự kiện): nạp lại ngay một lần cho chắc, và bộ theo dõi dựng lại vẫn bắt được thay đổi sau đó.
    /// </summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task WatcherError_ReloadsAndKeepsWatching()
    {
        var service = _service ?? throw new InvalidOperationException("Chưa khởi động.");
        await WaitQuietAsync();
        var before = Volatile.Read(ref _loads);

        service.OnWatcherError(new InternalBufferOverflowException());

        await WaitForAsync(() => Volatile.Read(ref _loads) > before, "nạp lại sau khi bộ theo dõi báo lỗi");
        await WaitQuietAsync();
        var afterError = Volatile.Read(ref _loads);
        await File.WriteAllTextAsync(Path.Combine(_directory, "a.json"), "{}");
        await WaitForAsync(() => Volatile.Read(ref _loads) > afterError, "bộ theo dõi dựng lại phải bắt được thay đổi tiếp theo");
    }

    /// <summary>Lỗi đến sau khi worker đã dừng (sự kiện muộn của hệ điều hành): không dựng lại bộ theo dõi, không nạp, không ném.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public async Task WatcherError_AfterStop_IsIgnored()
    {
        var service = _service ?? throw new InvalidOperationException("Chưa khởi động.");
        await service.StopAsync(CancellationToken.None);
        await WaitQuietAsync();
        var before = Volatile.Read(ref _loads);

        service.Invoking(s => s.OnWatcherError(null)).Should().NotThrow();
        await WaitQuietAsync();

        Volatile.Read(ref _loads).Should().Be(before);
    }

    /// <summary>Chờ sự kiện cũ lắng xuống (hẹn giờ 100 ms) để mốc đếm không bị lần nạp muộn của bước trước làm nhiễu.</summary>
    private static Task WaitQuietAsync() => Task.Delay(500);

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
