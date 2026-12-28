using System.Reflection;

namespace CacheAttributes.Internal;

/// <summary>
/// The caching behaviour for each method shape. Generic handlers are closed over the method's value
/// type once at registration, so a call does no generic reflection.
/// </summary>
internal static class Handlers
{
    public static Dictionary<MethodInfo, Func<Invocation, object?>> Create(Dictionary<MethodInfo, MethodPlan> plans) =>
        plans.ToDictionary(p => p.Key, p => Create(p.Value));

    private static Func<Invocation, object?> Create(MethodPlan plan) => plan switch
    {
        WritePlan write => write.ReturnKind switch
        {
            ReturnKind.Value => Bind(nameof(WriteSync), write.ValueType, write),
            _ => Bind(nameof(WriteAwaitable), write.ValueType, write),
        },
        ClearPlan clear => clear.ReturnKind switch
        {
            ReturnKind.Void or ReturnKind.Value => invocation => ClearSync(invocation, clear),
            ReturnKind.Task => invocation => ClearAsync(invocation, clear),
            ReturnKind.ValueTask => invocation => new ValueTask(ClearAsync(invocation, clear)),
            _ => Bind(nameof(ClearAwaitable), clear.ValueType!, clear),
        },
        _ => throw new ArgumentOutOfRangeException(nameof(plan)),
    };

    private static Func<Invocation, object?> Bind<TPlan>(string handler, Type valueType, TPlan plan)
    {
        var method = typeof(Handlers).GetMethod(handler, BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(valueType);
        var open = method.CreateDelegate<Func<Invocation, TPlan, object?>>();
        return invocation => open(invocation, plan);
    }

    private static object? WriteSync<T>(Invocation invocation, WritePlan plan)
    {
        var key = plan.Key.Resolve(invocation.Arguments);

        try
        {
            var cached = invocation.Cache.Get<T>(key);
            if (cached is { Hit: true, Value: not null }) return cached.Value;
        }
        catch (Exception exception)
        {
            Log.ReadFailed(invocation.Logger, exception, key, plan.MethodName);
        }

        var result = (T)invocation.Proceed()!;

        if (result is not null)
        {
            try
            {
                invocation.Cache.Set(key, result, plan.AbsoluteExpiration, plan.SlidingExpiration);
            }
            catch (Exception exception)
            {
                Log.WriteFailed(invocation.Logger, exception, key, plan.MethodName);
            }
        }

        return result;
    }

    private static object WriteAwaitable<T>(Invocation invocation, WritePlan plan)
    {
        var task = WriteAsync<T>(invocation, plan);
        return plan.ReturnKind == ReturnKind.ValueTaskOfValue ? new ValueTask<T>(task) : task;
    }

    private static async Task<T> WriteAsync<T>(Invocation invocation, WritePlan plan)
    {
        var key = plan.Key.Resolve(invocation.Arguments);

        try
        {
            var cached = await invocation.Cache.GetAsync<T>(key).ConfigureAwait(false);
            if (cached is { Hit: true, Value: not null }) return cached.Value;
        }
        catch (Exception exception)
        {
            Log.ReadFailed(invocation.Logger, exception, key, plan.MethodName);
        }

        var result = await ProceedAsync<T>(invocation, plan.ReturnKind).ConfigureAwait(false);

        if (result is not null)
        {
            try
            {
                await invocation.Cache.SetAsync(key, result, plan.AbsoluteExpiration, plan.SlidingExpiration).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                Log.WriteFailed(invocation.Logger, exception, key, plan.MethodName);
            }
        }

        return result;
    }

    private static object? ClearSync(Invocation invocation, ClearPlan plan)
    {
        var result = invocation.Proceed();

        foreach (var key in ResolveKeys(invocation, plan))
        {
            try
            {
                invocation.Cache.Remove(key);
            }
            catch (Exception exception)
            {
                Log.ClearFailed(invocation.Logger, exception, key, plan.MethodName);
            }
        }

        return result;
    }

    private static async Task ClearAsync(Invocation invocation, ClearPlan plan)
    {
        var pending = invocation.Proceed();
        await (plan.ReturnKind == ReturnKind.ValueTask ? ((ValueTask)pending!).AsTask() : (Task)pending!).ConfigureAwait(false);
        await RemoveKeysAsync(invocation, plan).ConfigureAwait(false);
    }

    private static object ClearAwaitable<T>(Invocation invocation, ClearPlan plan)
    {
        var task = ClearAsync<T>(invocation, plan);
        return plan.ReturnKind == ReturnKind.ValueTaskOfValue ? new ValueTask<T>(task) : task;
    }

    private static async Task<T> ClearAsync<T>(Invocation invocation, ClearPlan plan)
    {
        var result = await ProceedAsync<T>(invocation, plan.ReturnKind).ConfigureAwait(false);
        await RemoveKeysAsync(invocation, plan).ConfigureAwait(false);
        return result;
    }

    private static async Task RemoveKeysAsync(Invocation invocation, ClearPlan plan)
    {
        foreach (var key in ResolveKeys(invocation, plan))
        {
            try
            {
                await invocation.Cache.RemoveAsync(key).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                Log.ClearFailed(invocation.Logger, exception, key, plan.MethodName);
            }
        }
    }

    private static IEnumerable<string> ResolveKeys(Invocation invocation, ClearPlan plan)
    {
        foreach (var template in plan.Keys)
        {
            if (template.TryResolve(invocation.Arguments, out var key, out var nullPlaceholder))
                yield return key;
            else
                Log.ClearSkipped(invocation.Logger, plan.MethodName, template.NullPlaceholderMessage(nullPlaceholder));
        }
    }

    private static Task<T> ProceedAsync<T>(Invocation invocation, ReturnKind kind)
    {
        var pending = invocation.Proceed();
        return kind == ReturnKind.ValueTaskOfValue ? ((ValueTask<T>)pending!).AsTask() : (Task<T>)pending!;
    }
}
