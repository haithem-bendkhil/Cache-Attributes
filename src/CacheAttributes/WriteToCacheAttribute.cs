namespace CacheAttributes;

/// <summary>
/// Caches the return value of a method. On a cache hit the method is not executed;
/// on a miss the method runs and a non-null result is stored under the resolved key.
/// </summary>
/// <remarks>
/// Place the attribute on the implementation method of a service registered with
/// <c>AddCachedService</c>. Attributes on interface methods are ignored.
/// </remarks>
/// <param name="keyTemplate">
/// The cache key, optionally containing placeholders resolved from the method arguments,
/// such as <c>"user-{id}"</c> or <c>"orders-{query.CustomerId}-{query.Page}"</c>.
/// </param>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class WriteToCacheAttribute(string keyTemplate) : Attribute
{
    /// <summary>The cache key template.</summary>
    public string KeyTemplate { get; } = keyTemplate;

    /// <summary>
    /// Absolute expiration in seconds, relative to when the entry is written.
    /// <c>0</c> (the default) uses <see cref="CacheAttributesOptions.DefaultAbsoluteExpiration"/>.
    /// </summary>
    public int AbsoluteSeconds { get; set; }

    /// <summary>
    /// Sliding expiration in seconds. <c>0</c> (the default) disables sliding expiration.
    /// </summary>
    public int SlidingSeconds { get; set; }
}
