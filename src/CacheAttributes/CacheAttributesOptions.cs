using System.Text.Json;

namespace CacheAttributes;

/// <summary>Global settings for attribute-driven caching.</summary>
public sealed class CacheAttributesOptions
{
    /// <summary>
    /// Absolute expiration used when <c>[WriteToCache]</c> does not set <c>AbsoluteSeconds</c>,
    /// and by <see cref="ICache.SetAsync{T}"/> when no expiration is given. Must be positive.
    /// Defaults to 5 minutes.
    /// </summary>
    public TimeSpan DefaultAbsoluteExpiration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Serializer settings used for cached values.</summary>
    public JsonSerializerOptions SerializerOptions { get; set; } = new(JsonSerializerDefaults.Web);
}
