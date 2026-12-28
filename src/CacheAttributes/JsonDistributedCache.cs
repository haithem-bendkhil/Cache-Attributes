using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;

namespace CacheAttributes;

/// <summary><see cref="ICache"/> implementation that stores JSON in an <see cref="IDistributedCache"/>.</summary>
public sealed class JsonDistributedCache(IDistributedCache cache, IOptions<CacheAttributesOptions> options) : ICache
{
    private readonly CacheAttributesOptions _options = options.Value;

    /// <inheritdoc />
    public async Task<CacheResult<T>> GetAsync<T>(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        return Deserialize<T>(await cache.GetAsync(key, cancellationToken).ConfigureAwait(false));
    }

    /// <inheritdoc />
    public Task SetAsync<T>(
        string key,
        T value,
        TimeSpan? absoluteExpiration = null,
        TimeSpan? slidingExpiration = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(value);
        return cache.SetAsync(key, Serialize(value), EntryOptions(absoluteExpiration, slidingExpiration), cancellationToken);
    }

    /// <inheritdoc />
    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        return cache.RemoveAsync(key, cancellationToken);
    }

    // Synchronous counterparts so intercepted synchronous methods never block on async I/O.
    internal CacheResult<T> Get<T>(string key) => Deserialize<T>(cache.Get(key));

    internal void Set<T>(string key, T value, TimeSpan? absoluteExpiration, TimeSpan? slidingExpiration) =>
        cache.Set(key, Serialize(value), EntryOptions(absoluteExpiration, slidingExpiration));

    internal void Remove(string key) => cache.Remove(key);

    private CacheResult<T> Deserialize<T>(byte[]? bytes) =>
        bytes is null ? CacheResult<T>.Miss : new(true, JsonSerializer.Deserialize<T>(bytes, _options.SerializerOptions));

    private byte[] Serialize<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, _options.SerializerOptions);

    private DistributedCacheEntryOptions EntryOptions(TimeSpan? absolute, TimeSpan? sliding) => new()
    {
        AbsoluteExpirationRelativeToNow = absolute ?? _options.DefaultAbsoluteExpiration,
        SlidingExpiration = sliding,
    };
}
