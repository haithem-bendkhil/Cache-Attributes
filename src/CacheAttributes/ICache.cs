namespace CacheAttributes;

/// <summary>
/// Typed access to the cache used by the caching attributes, for cases the attributes do not cover.
/// Values are stored as JSON in the registered <see cref="Microsoft.Extensions.Caching.Distributed.IDistributedCache"/>.
/// </summary>
/// <remarks>Unlike the attributes, these methods propagate storage and serialization errors.</remarks>
public interface ICache
{
    /// <summary>Gets the value stored under <paramref name="key"/>.</summary>
    Task<CacheResult<T>> GetAsync<T>(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores <paramref name="value"/> under <paramref name="key"/>. When
    /// <paramref name="absoluteExpiration"/> is null, <see cref="CacheAttributesOptions.DefaultAbsoluteExpiration"/> is used.
    /// </summary>
    Task SetAsync<T>(
        string key,
        T value,
        TimeSpan? absoluteExpiration = null,
        TimeSpan? slidingExpiration = null,
        CancellationToken cancellationToken = default);

    /// <summary>Removes the value stored under <paramref name="key"/>, if any.</summary>
    Task RemoveAsync(string key, CancellationToken cancellationToken = default);
}

/// <summary>The outcome of a cache lookup.</summary>
/// <param name="Hit">Whether a value was found.</param>
/// <param name="Value">The cached value when <paramref name="Hit"/> is true; otherwise default.</param>
public readonly record struct CacheResult<T>(bool Hit, T? Value)
{
    /// <summary>A lookup that found nothing.</summary>
    public static CacheResult<T> Miss => default;
}
