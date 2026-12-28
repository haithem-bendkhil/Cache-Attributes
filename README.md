# CacheAttributes

[![CI](https://github.com/haithem-bendkhil/Cache-Attributes/actions/workflows/ci.yml/badge.svg)](https://github.com/haithem-bendkhil/Cache-Attributes/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/CacheAttributes.svg)](https://www.nuget.org/packages/CacheAttributes)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

Declarative method caching for .NET. Add `[WriteToCache]` or `[ClearFromCache]` to a service method and caching happens transparently; the method body and its callers stay unaware of the cache.

```csharp
public class ProductService(AppDbContext db) : IProductService
{
    [WriteToCache("product-{id}", AbsoluteSeconds = 300)]
    public Task<Product?> GetById(int id) => db.Products.FindAsync(id).AsTask();

    [ClearFromCache("product-{product.Id}")]
    public async Task Update(Product product)
    {
        db.Update(product);
        await db.SaveChangesAsync();
    }
}
```

- Works with `T`, `Task<T>` and `ValueTask<T>` methods (and `void`, `Task`, `ValueTask` for clearing).
- Keys are templates resolved from the method arguments, including nested properties.
- Built on `IDistributedCache`: in-memory out of the box, Redis with one line.
- Misconfigured attributes fail at startup, not in production.
- The cache is best-effort: if it is unavailable, your method simply runs.

## Getting started

```bash
dotnet add package CacheAttributes
dotnet add package CacheAttributes.Redis   # optional, for Redis
```

Register the caching infrastructure and each cached service by interface:

```csharp
builder.Services.AddCacheAttributes();                                   // in-memory
builder.Services.AddCachedService<IProductService, ProductService>();    // Scoped by default
```

For Redis, use:

```csharp
builder.Services.AddCacheAttributesRedis(redis => redis.Configuration = "localhost:6379");
```

`AddCacheAttributes` keeps any `IDistributedCache` you registered earlier, so any other provider works too.

`AddCachedService<TService, TImplementation>(lifetime)` registers the implementation and resolves `TService` as a proxy with the same lifetime.

## Attributes

### `[WriteToCache(keyTemplate)]`

On a hit the cached value is returned and the method does not run. On a miss the method runs and its result is stored, unless it is `null`.

| Property | Default | Meaning |
|---|---|---|
| `AbsoluteSeconds` | `0` = `DefaultAbsoluteExpiration` | Expiration relative to when the entry is written |
| `SlidingSeconds` | `0` = none | Entry expires if not read for this long |

### `[ClearFromCache(params keyTemplates)]`

Removes each key after the method completes successfully. If the method throws, or its task faults or is cancelled, nothing is removed. Keys are resolved after the method runs.

A method can carry only one of the two attributes. Attributes go on the **implementation** method; attributes on interface methods are ignored.

## Key templates

| Template | Arguments | Key |
|---|---|---|
| `"products"` | | `products` |
| `"product-{id}"` | `id = 42` | `product-42` |
| `"orders-{query.CustomerId}-{query.Page}"` | `query = { CustomerId = 7, Page = 2 }` | `orders-7-2` |

- Placeholders are a parameter name, optionally followed by a path of public properties.
- Values are formatted with the invariant culture.
- Values are inserted as-is. Make sure your keys are unique: with `"{a}-{b}"`, `a = "x-1", b = "2"` and `a = "x", b = "1-2"` produce the same key. Include a tenant or user identifier in keys for per-user data.

## Configuration

```csharp
builder.Services.AddCacheAttributes(options =>
{
    options.DefaultAbsoluteExpiration = TimeSpan.FromMinutes(10);   // default: 5 minutes
    options.SerializerOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
});
```

Values are stored as JSON with `System.Text.Json`, so cached types must round-trip through it.

## Manual access

Inject `ICache` for cases the attributes do not cover. It uses the same store and serializer:

```csharp
await cache.SetAsync("settings", settings, absoluteExpiration: TimeSpan.FromHours(1));
var result = await cache.GetAsync<Settings>("settings");
if (result.Hit) { /* use result.Value */ }
await cache.RemoveAsync("settings");
```

Unlike the attributes, `ICache` propagates storage and serialization errors.

## Failure behaviour

| Situation | Behaviour |
|---|---|
| Store unreachable, or a cached value cannot be deserialized | Warning logged; the method runs as if there were no cache |
| Writing or clearing fails | Warning logged; the method's result is returned |
| The method throws | Exception propagates unchanged; nothing is cached or cleared |
| `[WriteToCache]` placeholder is `null` at call time | `ArgumentException` naming the placeholder; the method does not run |
| `[ClearFromCache]` placeholder is `null` at call time | That key is skipped with a warning; other keys are cleared |

Logs contain keys only, never cached values.

> With Redis, a failing call waits for the client's timeouts before falling back. Set `connectTimeout` and `syncTimeout` in the Redis configuration to values that suit your latency budget.

## Startup validation

`AddCachedService` throws a `CacheAttributeConfigurationException` listing every problem in the service when:

- the service type is not an interface
- a method has both attributes
- `[WriteToCache]` is on a method without a return value
- `[WriteToCache]` returns an interface or abstract type that cannot be deserialized (collection interfaces such as `IReadOnlyList<T>` are fine)
- a key template is malformed or references an unknown parameter or property
- an expiration is negative
- `[ClearFromCache]` has no keys
- an attribute is on a generic method or a method with `ref`, `out` or `in` parameters

## Limitations

- Only services resolved through an interface are intercepted, and only calls made through that interface; a method calling another method on `this` bypasses the cache.
- Clearing is by exact key; there is no wildcard or tag-based invalidation.
- Concurrent misses for the same key each run the method; the last write wins.

## Sample

[`samples/CacheAttributes.Sample`](samples/CacheAttributes.Sample) is a minimal API that logs every store access, so cache hits are visible:

```bash
dotnet run --project samples/CacheAttributes.Sample
curl localhost:5186/products/1   # "Loading product 1 from the store"
curl localhost:5186/products/1   # served from the cache
```

Set `ConnectionStrings:Redis` to use Redis instead of the in-memory cache.

## Building and testing

Requires the .NET 10 SDK. The Redis tests start a Redis container and need Docker.

```bash
dotnet build
dotnet test
```

## Releasing

Pushing a version tag publishes both packages to nuget.org through the [release workflow](.github/workflows/release.yml), using nuget.org trusted publishing:

```bash
git tag v0.1.0
git push origin v0.1.0
```

## License

[MIT](LICENSE)
