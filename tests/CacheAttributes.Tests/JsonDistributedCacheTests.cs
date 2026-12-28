using System.Text;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace CacheAttributes.Tests;

public class JsonDistributedCacheTests
{
    private readonly MemoryDistributedCache _store = new(Options.Create(new MemoryDistributedCacheOptions()));
    private readonly JsonDistributedCache _cache;

    public JsonDistributedCacheTests() => _cache = new JsonDistributedCache(_store, Options.Create(new CacheAttributesOptions()));

    private sealed record Product(int Id, string Name, decimal Price);

    [Fact]
    public async Task Get_returns_miss_for_unknown_key()
    {
        var result = await _cache.GetAsync<Product>("missing");

        Assert.False(result.Hit);
        Assert.Null(result.Value);
    }

    [Fact]
    public async Task Set_then_get_round_trips_the_value()
    {
        var product = new Product(1, "Chair", 49.90m);

        await _cache.SetAsync("product-1", product);
        var result = await _cache.GetAsync<Product>("product-1");

        Assert.True(result.Hit);
        Assert.Equal(product, result.Value);
    }

    [Fact]
    public async Task Default_value_type_is_a_hit()
    {
        await _cache.SetAsync("count", 0);

        Assert.Equal(new CacheResult<int>(true, 0), await _cache.GetAsync<int>("count"));
    }

    [Fact]
    public async Task Remove_deletes_the_entry()
    {
        await _cache.SetAsync("k", "v");

        await _cache.RemoveAsync("k");

        Assert.False((await _cache.GetAsync<string>("k")).Hit);
    }

    [Fact]
    public async Task Set_rejects_null_values()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => _cache.SetAsync<string?>("k", null));
    }

    [Fact]
    public async Task Get_throws_when_stored_bytes_are_not_valid_json()
    {
        await _store.SetAsync("k", Encoding.UTF8.GetBytes("not json"));

        await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(() => _cache.GetAsync<Product>("k"));
    }

    [Fact]
    public async Task Entry_options_use_default_absolute_expiration_and_given_sliding()
    {
        var store = new RecordingDistributedCache();
        var cache = new JsonDistributedCache(store, Options.Create(new CacheAttributesOptions { DefaultAbsoluteExpiration = TimeSpan.FromMinutes(7) }));

        await cache.SetAsync("k", 1, slidingExpiration: TimeSpan.FromSeconds(30));

        Assert.Equal(TimeSpan.FromMinutes(7), store.LastOptions!.AbsoluteExpirationRelativeToNow);
        Assert.Equal(TimeSpan.FromSeconds(30), store.LastOptions.SlidingExpiration);
    }

    [Fact]
    public void Sync_members_round_trip()
    {
        _cache.Set("k", 42, TimeSpan.FromMinutes(1), null);

        Assert.Equal(new CacheResult<int>(true, 42), _cache.Get<int>("k"));

        _cache.Remove("k");
        Assert.False(_cache.Get<int>("k").Hit);
    }
}
