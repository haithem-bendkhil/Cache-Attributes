using System.Reflection;
using Microsoft.Extensions.Logging;

namespace CacheAttributes.Internal;

/// <summary>A single intercepted call.</summary>
internal sealed class Invocation(object target, MethodInfo method, object?[] arguments, JsonDistributedCache cache, ILogger logger)
{
    public object?[] Arguments { get; } = arguments;

    public JsonDistributedCache Cache { get; } = cache;

    public ILogger Logger { get; } = logger;

    /// <summary>Calls the real method. Exceptions surface unwrapped with their original stack trace.</summary>
    public object? Proceed() => method.Invoke(target, BindingFlags.DoNotWrapExceptions, null, Arguments, null);
}
