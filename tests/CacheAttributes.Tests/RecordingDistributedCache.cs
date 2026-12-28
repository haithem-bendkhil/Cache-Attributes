using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace CacheAttributes.Tests;

/// <summary>In-memory store that records entry options and can be switched to fail every operation.</summary>
internal sealed class RecordingDistributedCache : IDistributedCache
{
    private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));

    public DistributedCacheEntryOptions? LastOptions { get; private set; }

    public bool Fail { get; set; }

    public byte[]? Get(string key) => Guard(() => _inner.Get(key));

    public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => Guard(() => _inner.GetAsync(key, token));

    public void Set(string key, byte[] value, DistributedCacheEntryOptions options) =>
        Guard(() => { LastOptions = options; _inner.Set(key, value, options); return 0; });

    public Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default) =>
        Guard(() => { LastOptions = options; return _inner.SetAsync(key, value, options, token); });

    public void Refresh(string key) => Guard(() => { _inner.Refresh(key); return 0; });

    public Task RefreshAsync(string key, CancellationToken token = default) => Guard(() => _inner.RefreshAsync(key, token));

    public void Remove(string key) => Guard(() => { _inner.Remove(key); return 0; });

    public Task RemoveAsync(string key, CancellationToken token = default) => Guard(() => _inner.RemoveAsync(key, token));

    private T Guard<T>(Func<T> action) => Fail ? throw new InvalidOperationException("Cache store unavailable.") : action();
}
