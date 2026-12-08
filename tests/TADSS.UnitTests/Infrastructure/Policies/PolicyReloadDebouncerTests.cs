using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using TADSS.Infrastructure.Policies;
using Xunit;

namespace TADSS.UnitTests.Infrastructure.Policies;

/// <summary>
/// UT-16: <see cref="PolicyReloadDebouncer"/> với đồng hồ giả — gom nhiều sự kiện thành một lần nạp sau khoảng lặng, không bao giờ chạy hai lần nạp
/// cùng lúc, sự kiện đến khi đang nạp thì nạp thêm đúng một lần sau đó, lỗi chỉ được log và không làm hỏng lần sau.
/// Test đồng bộ (chờ bằng thăm dò, không <c>await</c>) và phần bất đồng bộ trong hàm giả dùng <c>ConfigureAwait(false)</c>: phần tiếp theo không xếp hàng sau các test khác trên ngữ cảnh đồng bộ của xUnit (khi chạy cả bộ, hàng đợi đó trễ hàng giây).
/// </summary>
public sealed class PolicyReloadDebouncerTests
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(1000);
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(30);

    private readonly FakeTimeProvider _clock = new();
    private int _calls;
    private int _concurrent;
    private int _maxConcurrent;
    private Func<CancellationToken, Task> _reload;

    public PolicyReloadDebouncerTests()
    {
        _reload = _ => Task.CompletedTask;
    }

    private PolicyReloadDebouncer Create() => new(
        async token =>
        {
            Interlocked.Increment(ref _calls);
            var now = Interlocked.Increment(ref _concurrent);
            InterlockedMax(ref _maxConcurrent, now);
            try
            {
                await _reload(token).ConfigureAwait(false);
            }
            finally
            {
                Interlocked.Decrement(ref _concurrent);
            }
        },
        Delay,
        _clock,
        NullLogger.Instance);

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while (value > (current = Volatile.Read(ref target)) && Interlocked.CompareExchange(ref target, value, current) != current)
        {
        }
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Signal_BeforeDelayElapses_DoesNotReload()
    {
        using var debouncer = Create();

        debouncer.Signal();
        _clock.Advance(Delay - TimeSpan.FromMilliseconds(1));

        _calls.Should().Be(0);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Signal_AfterDelay_ReloadsOnce()
    {
        using var debouncer = Create();

        debouncer.Signal();
        _clock.Advance(Delay);

        _calls.Should().Be(1);
        _clock.Advance(TimeSpan.FromHours(1));
        _calls.Should().Be(1, "không có sự kiện mới thì không nạp lại");
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Signal_BurstOfEvents_CollapsesIntoOneReloadAfterQuiet()
    {
        using var debouncer = Create();

        for (var i = 0; i < 5; i++)
        {
            debouncer.Signal();
            _clock.Advance(TimeSpan.FromMilliseconds(600));
        }

        _calls.Should().Be(0, "mỗi sự kiện mới đặt lại bộ đếm");
        _clock.Advance(TimeSpan.FromMilliseconds(400));
        _calls.Should().Be(1);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Signal_WhileReloading_RunsExactlyOneMoreAfterwardsNeverConcurrently()
    {
        var release = new TaskCompletionSource();
        _reload = async _ => await release.Task.ConfigureAwait(false);
        using var debouncer = Create();
        debouncer.Signal();
        _clock.Advance(Delay);
        WaitUntil(() => Volatile.Read(ref _calls) == 1);

        debouncer.Signal();
        debouncer.Signal();
        _clock.Advance(Delay);
        _calls.Should().Be(1, "lần nạp đầu còn chạy");

        _reload = _ => Task.CompletedTask;
        release.SetResult();
        // Hẹn giờ của lần nạp tiếp theo chỉ được đặt sau khi lần nạp đầu hoàn tất hẳn: tiến đồng hồ cho tới khi thấy nó chạy
        WaitUntil(() =>
        {
            _clock.Advance(Delay);
            return Volatile.Read(ref _calls) >= 2;
        });
        _clock.Advance(Delay * 3);

        _calls.Should().Be(2, "các sự kiện đến lúc đang nạp gộp thành đúng một lần nạp tiếp theo");
        _maxConcurrent.Should().Be(1);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Reload_Throws_IsSwallowedAndNextSignalStillWorks()
    {
        _reload = _ => throw new InvalidOperationException("boom");
        using var debouncer = Create();

        debouncer.Signal();
        _clock.Advance(Delay);
        WaitUntil(() => Volatile.Read(ref _concurrent) == 0);
        _reload = _ => Task.CompletedTask;
        debouncer.Signal();
        _clock.Advance(Delay);

        _calls.Should().Be(2);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Dispose_PendingSignal_NeverReloads()
    {
        var debouncer = Create();
        debouncer.Signal();

        debouncer.Dispose();
        _clock.Advance(Delay * 2);
        debouncer.Signal();
        _clock.Advance(Delay * 2);

        _calls.Should().Be(0);
    }

    /// <summary>Host có thể giải phóng hai lần (StopAsync rồi Dispose): lần thứ hai không ném và không làm sống lại hẹn giờ.</summary>
    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Dispose_Twice_IsIdempotent()
    {
        var debouncer = Create();
        debouncer.Signal();
        debouncer.Dispose();

        debouncer.Invoking(d => d.Dispose()).Should().NotThrow();
        debouncer.Signal();
        _clock.Advance(Delay * 2);

        _calls.Should().Be(0);
    }

    [Fact]
    [Trait("CatalogId", "UT-16")]
    public void Dispose_WhileReloading_CancelsTheTokenGivenToReload()
    {
        var token = CancellationToken.None;
        var entered = 0;
        _reload = async given =>
        {
            token = given;
            Volatile.Write(ref entered, 1);
            await Task.Delay(Timeout.Infinite, given).ConfigureAwait(false);
        };
        var debouncer = Create();
        debouncer.Signal();
        _clock.Advance(Delay);
        WaitUntil(() => Volatile.Read(ref entered) == 1);

        debouncer.Dispose();

        token.IsCancellationRequested.Should().BeTrue();
        WaitUntil(() => Volatile.Read(ref _concurrent) == 0);
    }

    private static void WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Deadline;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Điều kiện không đạt trong {Deadline.TotalSeconds:0} giây.");
            }

            Thread.Sleep(5);
        }
    }
}
