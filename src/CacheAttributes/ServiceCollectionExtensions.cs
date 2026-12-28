using CacheAttributes;
using CacheAttributes.Internal;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registration of attribute-driven caching.</summary>
public static class CacheAttributesServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ICache"/> and the caching infrastructure. If no
    /// <see cref="Caching.Distributed.IDistributedCache"/> is registered yet, an in-memory one is added.
    /// </summary>
    public static IServiceCollection AddCacheAttributes(this IServiceCollection services, Action<CacheAttributesOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = services.AddOptions<CacheAttributesOptions>();
        if (configure is not null) options.Configure(configure);
        options
            .Validate(o => o.DefaultAbsoluteExpiration > TimeSpan.Zero, "DefaultAbsoluteExpiration must be positive.")
            .Validate(o => o.SerializerOptions is not null, "SerializerOptions is required.");

        services.AddDistributedMemoryCache();
        services.TryAddSingleton<JsonDistributedCache>();
        services.TryAddSingleton<ICache>(provider => provider.GetRequiredService<JsonDistributedCache>());

        return services;
    }

    /// <summary>
    /// Registers <typeparamref name="TImplementation"/> behind a proxy for <typeparamref name="TService"/> that applies
    /// <see cref="WriteToCacheAttribute"/> and <see cref="ClearFromCacheAttribute"/> found on the implementation's methods.
    /// </summary>
    /// <exception cref="CacheAttributeConfigurationException">The attributes are used incorrectly.</exception>
    public static IServiceCollection AddCachedService<TService, TImplementation>(
        this IServiceCollection services,
        ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where TService : class
        where TImplementation : class, TService
    {
        ArgumentNullException.ThrowIfNull(services);

        var handlers = Handlers.Create(MethodPlanBuilder.Build(typeof(TService), typeof(TImplementation)));

        services.TryAdd(new ServiceDescriptor(typeof(TImplementation), typeof(TImplementation), lifetime));
        services.Add(new ServiceDescriptor(typeof(TService), provider =>
        {
            var cache = provider.GetService<JsonDistributedCache>()
                ?? throw new InvalidOperationException(
                    $"Call {nameof(AddCacheAttributes)}() before resolving cached service {typeof(TService).Name}.");

            var logger = provider.GetService<ILoggerFactory>()?.CreateLogger("CacheAttributes") ?? NullLogger.Instance;

            return CachingProxy<TService>.Create(provider.GetRequiredService<TImplementation>(), handlers, cache, logger);
        }, lifetime));

        return services;
    }
}
