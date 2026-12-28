namespace CacheAttributes;

/// <summary>
/// Thrown when a service registered with <c>AddCachedService</c> uses the caching attributes incorrectly.
/// The message lists every problem found in the service.
/// </summary>
public sealed class CacheAttributeConfigurationException : Exception
{
    /// <summary>Creates the exception for <paramref name="serviceType"/> with the given problems.</summary>
    public CacheAttributeConfigurationException(Type serviceType, IReadOnlyList<string> errors)
        : base($"Invalid cache attribute usage in {serviceType.FullName}:{Environment.NewLine} - "
               + string.Join(Environment.NewLine + " - ", errors))
    {
        ServiceType = serviceType;
        Errors = errors;
    }

    /// <summary>The service whose attributes are invalid.</summary>
    public Type ServiceType { get; }

    /// <summary>Each problem found, formatted as <c>Type.Method: description</c>.</summary>
    public IReadOnlyList<string> Errors { get; }
}
