using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace CacheAttributes.Tests;

public sealed record Product(int Id, string Name);

public sealed record ProductQuery(string? Category, int Page);

public interface IReadOnlyProducts
{
    Task<Product> GetInherited(int id);
}

public interface IProductService : IReadOnlyProducts
{
    Task<Product> Get(int id);
    ValueTask<Product> GetValueTask(int id);
    Product GetSync(int id);
    Task<Product?> Find(int id);
    Task<IReadOnlyList<Product>> Search(ProductQuery query);
    Task<Product> GetShortLived(int id);
    Task<Product> GetFailing(int id);
    Task Update(Product product);
    ValueTask UpdateValueTask(Product product);
    void Delete(int id);
    Task<Product> Rename(int id, string name);
    ValueTask<int> Purge(int id);
    Task UpdateAndFail(Product product);
    Task UpdateAndCancel(Product product);
    Task ClearByQuery(ProductQuery query);
    string Undecorated(int id);
}

/// <summary>Counts how often each method actually runs.</summary>
public sealed class ProductService : IProductService
{
    private readonly ConcurrentDictionary<string, int> _calls = new();

    public int Calls(string method) => _calls.GetValueOrDefault(method);

    private Product Hit(string method, int id, string name = "product")
    {
        _calls.AddOrUpdate(method, 1, (_, count) => count + 1);
        return new Product(id, name);
    }

    [WriteToCache("product-{id}")]
    public Task<Product> GetInherited(int id) => Task.FromResult(Hit(nameof(GetInherited), id));

    [WriteToCache("product-{id}")]
    public async Task<Product> Get(int id)
    {
        await Task.Yield();
        return Hit(nameof(Get), id);
    }

    [WriteToCache("product-{id}")]
    public ValueTask<Product> GetValueTask(int id) => ValueTask.FromResult(Hit(nameof(GetValueTask), id));

    [WriteToCache("product-{id}")]
    public Product GetSync(int id) => Hit(nameof(GetSync), id);

    [WriteToCache("found-{id}")]
    public Task<Product?> Find(int id)
    {
        Hit(nameof(Find), id);
        return Task.FromResult<Product?>(null);
    }

    [WriteToCache("search-{query.Category}-{query.Page}")]
    public Task<IReadOnlyList<Product>> Search(ProductQuery query) =>
        Task.FromResult<IReadOnlyList<Product>>([Hit(nameof(Search), query.Page)]);

    [WriteToCache("short-{id}", AbsoluteSeconds = 1)]
    public Task<Product> GetShortLived(int id) => Task.FromResult(Hit(nameof(GetShortLived), id));

    [WriteToCache("failing-{id}")]
    public Task<Product> GetFailing(int id) => throw new InvalidOperationException("database down");

    [ClearFromCache("product-{product.Id}", "search-{product.Name}-1")]
    public async Task Update(Product product)
    {
        await Task.Yield();
        Hit(nameof(Update), product.Id);
    }

    [ClearFromCache("product-{product.Id}")]
    public ValueTask UpdateValueTask(Product product)
    {
        Hit(nameof(UpdateValueTask), product.Id);
        return ValueTask.CompletedTask;
    }

    [ClearFromCache("product-{id}")]
    public void Delete(int id) => Hit(nameof(Delete), id);

    [ClearFromCache("product-{id}")]
    public Task<Product> Rename(int id, string name) => Task.FromResult(Hit(nameof(Rename), id, name));

    [ClearFromCache("product-{id}")]
    public ValueTask<int> Purge(int id) => ValueTask.FromResult(Hit(nameof(Purge), id).Id);

    [ClearFromCache("product-{product.Id}")]
    public async Task UpdateAndFail(Product product)
    {
        await Task.Yield();
        throw new InvalidOperationException("update failed");
    }

    [ClearFromCache("product-{product.Id}")]
    public Task UpdateAndCancel(Product product) => Task.FromCanceled(new CancellationToken(canceled: true));

    [ClearFromCache("search-{query.Category}-{query.Page}", "product-{query.Page}")]
    public Task ClearByQuery(ProductQuery query)
    {
        Hit(nameof(ClearByQuery), query.Page);
        return Task.CompletedTask;
    }

    public string Undecorated(int id) => $"{Hit(nameof(Undecorated), id).Name}-{id}";
}

public sealed class ListLoggerProvider : ILoggerProvider
{
    public ConcurrentQueue<(LogLevel Level, string Message)> Entries { get; } = new();

    public ILogger CreateLogger(string categoryName) => new ListLogger(Entries);

    public void Dispose()
    {
    }

    private sealed class ListLogger(ConcurrentQueue<(LogLevel, string)> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            entries.Enqueue((logLevel, formatter(state, exception)));
    }
}
