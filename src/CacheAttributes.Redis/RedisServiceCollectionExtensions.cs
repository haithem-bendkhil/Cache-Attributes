using CacheAttributes;
using Microsoft.Extensions.Caching.StackExchangeRedis;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of attribute-driven caching backed by Redis.</summary>
public static class CacheAttributesRedisServiceCollectionExtensions
{
    /// <summary>
    /// Registers Redis as the <see cref="Caching.Distributed.IDistributedCache"/> and adds the caching
    /// infrastructure, equivalent to <c>AddStackExchangeRedisCache</c> followed by <c>AddCacheAttributes</c>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configureRedis">Redis connection settings, such as <see cref="RedisCacheOptions.Configuration"/>.</param>
    /// <param name="configure">Optional caching settings.</param>
    public static IServiceCollection AddCacheAttributesRedis(
        this IServiceCollection services,
        Action<RedisCacheOptions> configureRedis,
        Action<CacheAttributesOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureRedis);

        // Registered first so the in-memory fallback in AddCacheAttributes is skipped.
        services.AddStackExchangeRedisCache(configureRedis);
        return services.AddCacheAttributes(configure);
    }
}
