using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CacheAttributes.Tests;

public sealed class CachedServiceTests : IDisposable
{
    private readonly RecordingDistributedCache _store = new();
    private readonly ListLoggerProvider _logs = new();
    private readonly ServiceProvider _provider;
    private readonly IProductService _service;
    private readonly ProductService _target;
    private readonly ICache _cache;

    public CachedServiceTests()
    {
        var services = new ServiceCollection()
            .AddLogging(builder => builder.AddProvider(_logs))
            .AddSingleton<IDistributedCache>(_store)
            .AddCacheAttributes(options => options.DefaultAbsoluteExpiration = TimeSpan.FromMinutes(10))
            .AddCachedService<IProductService, ProductService>(ServiceLifetime.Singleton);

        _provider = services.BuildServiceProvider();
        _service = _provider.GetRequiredService<IProductService>();
        _target = _provider.GetRequiredService<ProductService>();
        _cache = _provider.GetRequiredService<ICache>();
    }

    public void Dispose() => _provider.Dispose();

    private IEnumerable<string> Warnings => _logs.Entries.Where(e => e.Level == LogLevel.Warning).Select(e => e.Message);

    [Fact]
    public void Resolves_a_proxy_instead_of_the_implementation()
    {
        Assert.IsNotType<ProductService>(_service);
    }

    [Fact]
    public async Task Task_result_is_cached_per_resolved_key()
    {
        var first = await _service.Get(1);
        var second = await _service.Get(1);
        await _service.Get(2);

        Assert.Equal(first, second);
        Assert.Equal(2, _target.Calls(nameof(ProductService.Get)));
        Assert.True((await _cache.GetAsync<Product>("product-1")).Hit);
    }

    [Fact]
    public async Task ValueTask_result_is_cached()
    {
        await _service.GetValueTask(1);
        var second = await _service.GetValueTask(1);

        Assert.Equal(new Product(1, "product"), second);
        Assert.Equal(1, _target.Calls(nameof(ProductService.GetValueTask)));
    }

    [Fact]
    public void Synchronous_result_is_cached()
    {
        _service.GetSync(1);
        var second = _service.GetSync(1);

        Assert.Equal(new Product(1, "product"), second);
        Assert.Equal(1, _target.Calls(nameof(ProductService.GetSync)));
    }

    [Fact]
    public async Task Methods_from_inherited_interfaces_are_cached()
    {
        await _service.GetInherited(1);
        await _service.GetInherited(1);

        Assert.Equal(1, _target.Calls(nameof(ProductService.GetInherited)));
    }

    [Fact]
    public async Task Existing_entry_is_returned_without_running_the_method()
    {
        await _cache.SetAsync("product-5", new Product(5, "from cache"));

        Assert.Equal("from cache", (await _service.Get(5)).Name);
        Assert.Equal(0, _target.Calls(nameof(ProductService.Get)));
    }

    [Fact]
    public async Task Nested_property_placeholders_and_collections_are_cached()
    {
        await _service.Search(new ProductQuery("chairs", 2));
        var second = await _service.Search(new ProductQuery("chairs", 2));

        Assert.Equal([new Product(2, "product")], second);
        Assert.Equal(1, _target.Calls(nameof(ProductService.Search)));
        Assert.True((await _cache.GetAsync<List<Product>>("search-chairs-2")).Hit);
    }

    [Fact]
    public async Task Null_result_is_returned_but_not_cached()
    {
        Assert.Null(await _service.Find(1));
        Assert.Null(await _service.Find(1));

        Assert.Equal(2, _target.Calls(nameof(ProductService.Find)));
        Assert.False((await _cache.GetAsync<Product>("found-1")).Hit);
    }

    [Fact]
    public async Task Null_placeholder_on_write_throws_without_running_the_method()
    {
        var exception = await Assert.ThrowsAsync<ArgumentException>(() => _service.Search(new ProductQuery(null, 1)));

        Assert.Contains("{query.Category}", exception.Message);
        Assert.Equal(0, _target.Calls(nameof(ProductService.Search)));
    }

    [Fact]
    public async Task Method_exceptions_propagate_unchanged_and_nothing_is_cached()
    {
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => _service.GetFailing(1));

        Assert.Equal("database down", exception.Message);
        Assert.Contains(nameof(ProductService.GetFailing), exception.StackTrace);
        Assert.False((await _cache.GetAsync<Product>("failing-1")).Hit);
    }

    [Fact]
    public async Task Entries_use_the_attribute_expiration_or_the_default()
    {
        await _service.GetShortLived(1);
        Assert.Equal(TimeSpan.FromSeconds(1), _store.LastOptions!.AbsoluteExpirationRelativeToNow);

        await _service.Get(1);
        Assert.Equal(TimeSpan.FromMinutes(10), _store.LastOptions!.AbsoluteExpirationRelativeToNow);
        Assert.Null(_store.LastOptions.SlidingExpiration);
    }

    [Fact]
    public async Task Entries_expire()
    {
        await _service.GetShortLived(1);
        await Task.Delay(TimeSpan.FromMilliseconds(1500));
        await _service.GetShortLived(1);

        Assert.Equal(2, _target.Calls(nameof(ProductService.GetShortLived)));
    }

    [Fact]
    public async Task Clear_removes_every_resolved_key_after_success()
    {
        await _cache.SetAsync("product-1", new Product(1, "stale"));
        await _cache.SetAsync("search-chair-1", new Product(1, "stale"));

        await _service.Update(new Product(1, "chair"));

        Assert.Equal(1, _target.Calls(nameof(ProductService.Update)));
        Assert.False((await _cache.GetAsync<Product>("product-1")).Hit);
        Assert.False((await _cache.GetAsync<Product>("search-chair-1")).Hit);
    }

    [Fact]
    public async Task Clear_works_for_every_return_shape()
    {
        async Task AssertCleared(Func<Task> act)
        {
            await _cache.SetAsync("product-1", new Product(1, "stale"));
            await act();
            Assert.False((await _cache.GetAsync<Product>("product-1")).Hit);
        }

        await AssertCleared(async () => await _service.UpdateValueTask(new Product(1, "x")));
        await AssertCleared(() => { _service.Delete(1); return Task.CompletedTask; });
        await AssertCleared(async () => Assert.Equal("renamed", (await _service.Rename(1, "renamed")).Name));
        await AssertCleared(async () => Assert.Equal(1, await _service.Purge(1)));
    }

    [Fact]
    public async Task Clear_does_nothing_when_the_method_fails()
    {
        await _cache.SetAsync("product-1", new Product(1, "kept"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.UpdateAndFail(new Product(1, "x")));
        await Assert.ThrowsAsync<TaskCanceledException>(() => _service.UpdateAndCancel(new Product(1, "x")));

        Assert.True((await _cache.GetAsync<Product>("product-1")).Hit);
    }

    [Fact]
    public async Task Clear_skips_unresolvable_keys_with_a_warning_and_clears_the_rest()
    {
        await _cache.SetAsync("product-3", new Product(3, "stale"));

        await _service.ClearByQuery(new ProductQuery(null, 3));

        Assert.Equal(1, _target.Calls(nameof(ProductService.ClearByQuery)));
        Assert.False((await _cache.GetAsync<Product>("product-3")).Hit);
        Assert.Contains(Warnings, w => w.Contains("{query.Category}"));
    }

    [Fact]
    public async Task Store_failures_are_logged_and_the_method_still_runs()
    {
        _store.Fail = true;

        Assert.Equal(new Product(1, "product"), await _service.Get(1));
        Assert.Equal(new Product(1, "product"), _service.GetSync(1));
        await _service.Update(new Product(1, "x"));
        _service.Delete(1);

        Assert.Equal(1, _target.Calls(nameof(ProductService.Get)));
        Assert.Contains(Warnings, w => w.StartsWith("Cache read failed for key 'product-1'"));
        Assert.Contains(Warnings, w => w.StartsWith("Cache write failed for key 'product-1'"));
        Assert.Contains(Warnings, w => w.StartsWith("Cache clear failed for key 'product-1'"));
    }

    [Fact]
    public async Task Unreadable_entry_is_treated_as_a_miss_and_overwritten()
    {
        await _store.SetAsync("product-1", "not json"u8.ToArray(), new DistributedCacheEntryOptions());

        Assert.Equal(new Product(1, "product"), await _service.Get(1));
        Assert.Equal(new Product(1, "product"), (await _cache.GetAsync<Product>("product-1")).Value);
        Assert.Contains(Warnings, w => w.StartsWith("Cache read failed for key 'product-1'"));
    }

    [Fact]
    public void Undecorated_methods_pass_through()
    {
        Assert.Equal("product-1", _service.Undecorated(1));
        Assert.Equal("product-1", _service.Undecorated(1));

        Assert.Equal(2, _target.Calls(nameof(ProductService.Undecorated)));
    }
}

public class RegistrationTests
{
    [Theory]
    [InlineData(ServiceLifetime.Singleton)]
    [InlineData(ServiceLifetime.Scoped)]
    [InlineData(ServiceLifetime.Transient)]
    public void Proxy_follows_the_requested_lifetime(ServiceLifetime lifetime)
    {
        using var provider = new ServiceCollection()
            .AddCacheAttributes()
            .AddCachedService<IProductService, ProductService>(lifetime)
            .BuildServiceProvider();

        using var scope1 = provider.CreateScope();
        using var scope2 = provider.CreateScope();
        var a = scope1.ServiceProvider.GetRequiredService<IProductService>();
        var b = scope1.ServiceProvider.GetRequiredService<IProductService>();
        var c = scope2.ServiceProvider.GetRequiredService<IProductService>();

        Assert.Equal(lifetime != ServiceLifetime.Transient, ReferenceEquals(a, b));
        Assert.Equal(lifetime == ServiceLifetime.Singleton, ReferenceEquals(a, c));
    }

    [Fact]
    public void Invalid_attribute_usage_fails_at_registration()
    {
        Assert.Throws<CacheAttributeConfigurationException>(
            () => new ServiceCollection().AddCachedService<MethodPlanBuilderTests.IInvalid, MethodPlanBuilderTests.Invalid>());
    }

    [Fact]
    public void Resolving_without_AddCacheAttributes_explains_the_fix()
    {
        using var provider = new ServiceCollection().AddCachedService<IProductService, ProductService>().BuildServiceProvider();

        var exception = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IProductService>());
        Assert.Contains("AddCacheAttributes", exception.Message);
    }

    [Fact]
    public void Non_positive_default_expiration_is_rejected()
    {
        using var provider = new ServiceCollection()
            .AddCacheAttributes(options => options.DefaultAbsoluteExpiration = TimeSpan.Zero)
            .BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<ICache>());
    }

    [Fact]
    public void In_memory_store_is_registered_by_default()
    {
        using var provider = new ServiceCollection().AddCacheAttributes().BuildServiceProvider();

        Assert.IsType<Microsoft.Extensions.Caching.Distributed.MemoryDistributedCache>(provider.GetRequiredService<IDistributedCache>());
    }
}
