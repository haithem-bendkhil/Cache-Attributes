using System.Reflection;
using Microsoft.Extensions.Logging;

namespace CacheAttributes.Internal;

/// <summary>Runtime proxy for <typeparamref name="TService"/> that applies the cache attributes of its target.</summary>
internal class CachingProxy<TService> : DispatchProxy
    where TService : class
{
    private TService _target = null!;
    private IReadOnlyDictionary<MethodInfo, Func<Invocation, object?>> _handlers = null!;
    private JsonDistributedCache _cache = null!;
    private ILogger _logger = null!;

    public static TService Create(
        TService target,
        IReadOnlyDictionary<MethodInfo, Func<Invocation, object?>> handlers,
        JsonDistributedCache cache,
        ILogger logger)
    {
        var proxy = DispatchProxy.Create<TService, CachingProxy<TService>>();
        var self = (CachingProxy<TService>)(object)proxy;
        self._target = target;
        self._handlers = handlers;
        self._cache = cache;
        self._logger = logger;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(targetMethod);

        var invocation = new Invocation(_target, targetMethod, args ?? [], _cache, _logger);

        return _handlers.TryGetValue(targetMethod, out var handler) ? handler(invocation) : invocation.Proceed();
    }
}
