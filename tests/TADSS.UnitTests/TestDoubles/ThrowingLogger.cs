using Microsoft.Extensions.Logging;

namespace TADSS.UnitTests.TestDoubles;

/// <summary>
/// Logger viết tay ném <see cref="InvalidOperationException"/> khi ghi ở đúng mức <c>throwAt</c> (giả lập lỗi bất ngờ ở giữa một bước mà mã phải tự bắt),
/// các mức khác được ghi lại để test kiểm cảnh báo/lỗi mà chỗ bắt lỗi để lại.
/// </summary>
internal sealed class ThrowingLogger<T> : ILogger<T>
{
    private readonly LogLevel _throwAt;
    private readonly List<(LogLevel Level, string Message)> _entries = [];

    public ThrowingLogger(LogLevel throwAt)
    {
        _throwAt = throwAt;
    }

    /// <summary>Các bản ghi không bị ném, theo thứ tự.</summary>
    public IReadOnlyList<(LogLevel Level, string Message)> Entries
    {
        get
        {
            lock (_entries)
            {
                return _entries.ToArray();
            }
        }
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (logLevel == _throwAt)
        {
            throw new InvalidOperationException($"Lỗi giả khi ghi log mức {logLevel}.");
        }

        lock (_entries)
        {
            _entries.Add((logLevel, formatter(state, exception)));
        }
    }
}