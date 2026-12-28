namespace CacheAttributes;

/// <summary>
/// Removes cache entries after the method completes successfully. Nothing is removed when the
/// method throws. Failures while clearing are logged and never affect the method's outcome.
/// </summary>
/// <remarks>
/// Place the attribute on the implementation method of a service registered with
/// <c>AddCachedService</c>. Attributes on interface methods are ignored.
/// </remarks>
/// <param name="keyTemplates">
/// The cache keys to remove, optionally containing placeholders resolved from the method
/// arguments, such as <c>"user-{user.Id}"</c>.
/// </param>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class ClearFromCacheAttribute(params string[] keyTemplates) : Attribute
{
    /// <summary>The cache key templates to remove.</summary>
    public string[] KeyTemplates { get; } = keyTemplates;
}
