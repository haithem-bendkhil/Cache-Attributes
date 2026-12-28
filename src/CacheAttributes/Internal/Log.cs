using Microsoft.Extensions.Logging;

namespace CacheAttributes.Internal;

// Only keys are logged, never cached values, since values may contain sensitive data.
internal static partial class Log
{
    [LoggerMessage(1, LogLevel.Warning, "Cache read failed for key '{Key}' in {Method}; executing the method without the cache.")]
    public static partial void ReadFailed(ILogger logger, Exception exception, string key, string method);

    [LoggerMessage(2, LogLevel.Warning, "Cache write failed for key '{Key}' in {Method}; the result was returned but not cached.")]
    public static partial void WriteFailed(ILogger logger, Exception exception, string key, string method);

    [LoggerMessage(3, LogLevel.Warning, "Cache clear failed for key '{Key}' in {Method}; the entry may be stale until it expires.")]
    public static partial void ClearFailed(ILogger logger, Exception exception, string key, string method);

    [LoggerMessage(4, LogLevel.Warning, "Skipped clearing a cache key in {Method}: {Reason}")]
    public static partial void ClearSkipped(ILogger logger, string method, string reason);
}
