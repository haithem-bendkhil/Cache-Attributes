using System.Reflection;

namespace CacheAttributes.Internal;

/// <summary>
/// Reads the cache attributes of <c>TImplementation</c> for every method of <c>TService</c>,
/// validates them and builds the per-method plans used at call time.
/// </summary>
internal static class MethodPlanBuilder
{
    // Abstract types System.Text.Json can still deserialize into a concrete collection.
    private static readonly HashSet<Type> SupportedCollectionInterfaces =
    [
        typeof(IEnumerable<>), typeof(ICollection<>), typeof(IList<>), typeof(IReadOnlyCollection<>),
        typeof(IReadOnlyList<>), typeof(ISet<>), typeof(IReadOnlySet<>), typeof(IDictionary<,>),
        typeof(IReadOnlyDictionary<,>),
    ];

    /// <summary>Builds the plans, keyed by interface method; throws if any attribute usage is invalid.</summary>
    public static Dictionary<MethodInfo, MethodPlan> Build(Type serviceType, Type implementationType)
    {
        var errors = new List<string>();
        var plans = new Dictionary<MethodInfo, MethodPlan>();

        if (!serviceType.IsInterface)
        {
            errors.Add($"{serviceType.Name}: cached services must be registered by interface");
            throw new CacheAttributeConfigurationException(serviceType, errors);
        }

        foreach (var contract in new[] { serviceType }.Concat(serviceType.GetInterfaces()))
        {
            var map = implementationType.GetInterfaceMap(contract);

            for (var i = 0; i < map.InterfaceMethods.Length; i++)
            {
                var plan = BuildPlan(map.InterfaceMethods[i], map.TargetMethods[i], implementationType, errors);
                if (plan is not null) plans[map.InterfaceMethods[i]] = plan;
            }
        }

        return errors.Count == 0 ? plans : throw new CacheAttributeConfigurationException(serviceType, errors);
    }

    private static MethodPlan? BuildPlan(MethodInfo contract, MethodInfo implementation, Type implementationType, List<string> errors)
    {
        var write = implementation.GetCustomAttribute<WriteToCacheAttribute>();
        var clear = implementation.GetCustomAttribute<ClearFromCacheAttribute>();
        if (write is null && clear is null) return null;

        var name = $"{implementationType.Name}.{contract.Name}";
        var methodErrors = new List<string>();
        var (kind, valueType) = Classify(contract.ReturnType);
        // Templates use the implementation's parameter names, since that is where the attribute is written.
        var parameters = implementation.GetParameters();

        if (write is not null && clear is not null)
            methodErrors.Add("a method can have only one cache attribute");

        if (contract.IsGenericMethodDefinition)
            methodErrors.Add("cache attributes are not supported on generic methods");

        if (Array.Exists(parameters, p => p.ParameterType.IsByRef))
            methodErrors.Add("cache attributes are not supported on methods with ref, out or in parameters");

        MethodPlan? plan = null;

        if (write is not null && clear is null)
        {
            if (valueType is null)
                methodErrors.Add("[WriteToCache] requires a method that returns a value");
            else if (!IsDeserializable(valueType))
                methodErrors.Add($"[WriteToCache] return type '{valueType.Name}' is abstract or an interface and cannot be read back from the cache");

            if (write.AbsoluteSeconds < 0 || write.SlidingSeconds < 0)
                methodErrors.Add("[WriteToCache] expiration seconds cannot be negative");

            var key = KeyTemplate.Parse(write.KeyTemplate, parameters, methodErrors);

            if (methodErrors.Count == 0)
                plan = new WritePlan(name, kind, valueType!, key!, Seconds(write.AbsoluteSeconds), Seconds(write.SlidingSeconds));
        }
        else if (clear is not null && write is null)
        {
            if (clear.KeyTemplates is not { Length: > 0 })
                methodErrors.Add("[ClearFromCache] requires at least one key template");

            var keys = (clear.KeyTemplates ?? []).Select(t => KeyTemplate.Parse(t, parameters, methodErrors)).ToArray();

            if (methodErrors.Count == 0)
                plan = new ClearPlan(name, kind, valueType, keys!);
        }

        errors.AddRange(methodErrors.Select(e => $"{name}: {e}"));
        return plan;
    }

    internal static (ReturnKind Kind, Type? ValueType) Classify(Type returnType)
    {
        if (returnType == typeof(void)) return (ReturnKind.Void, null);
        if (returnType == typeof(Task)) return (ReturnKind.Task, null);
        if (returnType == typeof(ValueTask)) return (ReturnKind.ValueTask, null);

        if (returnType.IsGenericType)
        {
            var definition = returnType.GetGenericTypeDefinition();
            if (definition == typeof(Task<>)) return (ReturnKind.TaskOfValue, returnType.GetGenericArguments()[0]);
            if (definition == typeof(ValueTask<>)) return (ReturnKind.ValueTaskOfValue, returnType.GetGenericArguments()[0]);
        }

        return (ReturnKind.Value, returnType);
    }

    private static bool IsDeserializable(Type type) =>
        !(type.IsInterface || type.IsAbstract)
        || (type.IsGenericType && SupportedCollectionInterfaces.Contains(type.GetGenericTypeDefinition()));

    private static TimeSpan? Seconds(int seconds) => seconds > 0 ? TimeSpan.FromSeconds(seconds) : null;
}
