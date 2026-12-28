using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.Redis;

namespace CacheAttributes.Redis.Tests;

public sealed record Order(int Id, decimal Total);

public interface IOrderService
{
    Task<Order> Get(int id);
    Task<Order> GetShortLived(int id);
    Task Cancel(int id);
}

public sealed class OrderService : IOrderService
{
    public ConcurrentDictionary<string, int> Calls { get; } = new();

    private Order Hit(string method, int id)
    {
        Calls.AddOrUpdate(method, 1, (_, count) => count + 1);
        return new Order(id, 10.5m);
    }

    [WriteToCache("order-{id}")]
    public Task<Order> Get(int id) => Task.FromResult(Hit(nameof(Get), id));

    [WriteToCache("order-short-{id}", AbsoluteSeconds = 1)]
    public Task<Order> GetShortLived(int id) => Task.FromResult(Hit(nameof(GetShortLived), id));

    [ClearFromCache("order-{id}")]
    public Task Cancel(int id) => Task.CompletedTask;
}

public sealed class RedisFixture : IAsyncLifetime
{
    public RedisContainer Container { get; } = new RedisBuilder("redis:7-alpine").Build();

    public Task InitializeAsync() => Container.StartAsync();

    public Task DisposeAsync() => Container.DisposeAsync().AsTask();
}

public sealed class RedisCacheTests(RedisFixture redis) : IClassFixture<RedisFixture>
{
    private ServiceProvider Build(string configuration) => new ServiceCollection()
        .AddCacheAttributesRedis(options =>
        {
            options.Configuration = configuration;
            options.InstanceName = $"tests-{Guid.NewGuid():N}:";
        })
        .AddCachedService<IOrderService, OrderService>(ServiceLifetime.Singleton)
        .BuildServiceProvider();

    [Fact]
    public void Redis_is_the_registered_store()
    {
        using var provider = Build(redis.Container.GetConnectionString());

        Assert.IsAssignableFrom<RedisCache>(provider.GetRequiredService<IDistributedCache>());
    }

    [Fact]
    public async Task Caches_and_clears_through_redis()
    {
        using var provider = Build(redis.Container.GetConnectionString());
        var service = provider.GetRequiredService<IOrderService>();
        var target = provider.GetRequiredService<OrderService>();

        Assert.Equal(new Order(1, 10.5m), await service.Get(1));
        Assert.Equal(new Order(1, 10.5m), await service.Get(1));
        Assert.Equal(1, target.Calls[nameof(OrderService.Get)]);

        await service.Cancel(1);
        await service.Get(1);
        Assert.Equal(2, target.Calls[nameof(OrderService.Get)]);
    }

    [Fact]
    public async Task Redis_expires_entries()
    {
        using var provider = Build(redis.Container.GetConnectionString());
        var service = provider.GetRequiredService<IOrderService>();
        var target = provider.GetRequiredService<OrderService>();

        await service.GetShortLived(1);
        await Task.Delay(TimeSpan.FromMilliseconds(1500));
        await service.GetShortLived(1);

        Assert.Equal(2, target.Calls[nameof(OrderService.GetShortLived)]);
    }

    [Fact]
    public async Task Unreachable_redis_falls_back_to_running_the_method()
    {
        using var provider = Build("127.0.0.1:1,connectTimeout=200,connectRetry=0,abortConnect=true");
        var service = provider.GetRequiredService<IOrderService>();

        Assert.Equal(new Order(1, 10.5m), await service.Get(1));
        await service.Cancel(1);
    }
}
