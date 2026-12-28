using System.Collections.Concurrent;
using CacheAttributes;

namespace CacheAttributes.Sample;

public sealed record Product(int Id, string Name, string Category, decimal Price);

public sealed record ProductQuery(string Category, int Page);

public sealed record ProductUpdate(string Name, decimal Price);

public interface IProductService
{
    Task<Product?> GetById(int id);
    Task<IReadOnlyList<Product>> Search(ProductQuery query);
    int Count();
    Task<bool> Update(int id, ProductUpdate update);
}

public sealed class ProductService(ProductStore store, ILogger<ProductService> logger) : IProductService
{
    private const int PageSize = 2;

    [WriteToCache("product-{id}", AbsoluteSeconds = 60, SlidingSeconds = 20)]
    public async Task<Product?> GetById(int id)
    {
        await store.SimulateLatency();
        logger.LogInformation("Loading product {Id} from the store", id);
        return store.Products.GetValueOrDefault(id);
    }

    [WriteToCache("products-{query.Category}-page-{query.Page}")]
    public async Task<IReadOnlyList<Product>> Search(ProductQuery query)
    {
        await store.SimulateLatency();
        logger.LogInformation("Searching {Category} page {Page} in the store", query.Category, query.Page);
        return store.Products.Values
            .Where(p => string.Equals(p.Category, query.Category, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.Id)
            .Skip((query.Page - 1) * PageSize)
            .Take(PageSize)
            .ToList();
    }

    [WriteToCache("products-count", AbsoluteSeconds = 30)]
    public int Count()
    {
        logger.LogInformation("Counting products in the store");
        return store.Products.Count;
    }

    // Search pages are not cleared here: they expire with the default expiration.
    [ClearFromCache("product-{id}")]
    public async Task<bool> Update(int id, ProductUpdate update)
    {
        await store.SimulateLatency();
        if (!store.Products.TryGetValue(id, out var existing)) return false;

        store.Products[id] = existing with { Name = update.Name, Price = update.Price };
        return true;
    }
}

/// <summary>Stands in for a database.</summary>
public sealed class ProductStore
{
    public ConcurrentDictionary<int, Product> Products { get; } = new(new Dictionary<int, Product>
    {
        [1] = new(1, "Oak chair", "chairs", 89.00m),
        [2] = new(2, "Steel chair", "chairs", 59.50m),
        [3] = new(3, "Bar stool", "chairs", 45.00m),
        [4] = new(4, "Desk lamp", "lighting", 24.90m),
    });

    public Task SimulateLatency() => Task.Delay(300);
}
