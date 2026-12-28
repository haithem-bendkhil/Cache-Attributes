namespace CacheAttributes.Internal;

internal enum ReturnKind
{
    Void,
    Task,
    ValueTask,
    Value,
    TaskOfValue,
    ValueTaskOfValue,
}

/// <summary>Everything needed to apply a cache attribute to one interface method, computed at registration.</summary>
internal abstract record MethodPlan(string MethodName, ReturnKind ReturnKind);

internal sealed record WritePlan(
    string MethodName,
    ReturnKind ReturnKind,
    Type ValueType,
    KeyTemplate Key,
    TimeSpan? AbsoluteExpiration,
    TimeSpan? SlidingExpiration) : MethodPlan(MethodName, ReturnKind);

internal sealed record ClearPlan(
    string MethodName,
    ReturnKind ReturnKind,
    Type? ValueType,
    KeyTemplate[] Keys) : MethodPlan(MethodName, ReturnKind);
