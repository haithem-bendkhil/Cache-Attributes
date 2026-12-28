using CacheAttributes.Internal;

namespace CacheAttributes.Tests;

public class MethodPlanBuilderTests
{
    public sealed record Item(int Id);

    public interface IBase
    {
        Task<Item> GetBase(int id);
    }

    public interface IValid : IBase
    {
        Task<Item> Get(int id);
        ValueTask<Item> GetValueTask(int id);
        Item GetSync(int id);
        Task<IReadOnlyList<Item>> List(int page);
        Task Update(Item item);
        void Delete(int id);
        string Undecorated();
        Task<Item> DecoratedOnInterfaceOnly(int id);
    }

    public sealed class Valid : IValid
    {
        [WriteToCache("base-{id}")] public Task<Item> GetBase(int id) => throw new NotImplementedException();
        [WriteToCache("item-{id}", AbsoluteSeconds = 30, SlidingSeconds = 10)] public Task<Item> Get(int id) => throw new NotImplementedException();
        [WriteToCache("item-{id}")] public ValueTask<Item> GetValueTask(int id) => throw new NotImplementedException();
        [WriteToCache("item-{id}")] public Item GetSync(int id) => throw new NotImplementedException();
        [WriteToCache("items-{page}")] public Task<IReadOnlyList<Item>> List(int page) => throw new NotImplementedException();
        [ClearFromCache("item-{item.Id}", "items-1")] public Task Update(Item item) => throw new NotImplementedException();
        [ClearFromCache("item-{id}")] public void Delete(int id) => throw new NotImplementedException();
        public string Undecorated() => throw new NotImplementedException();
        public Task<Item> DecoratedOnInterfaceOnly(int id) => throw new NotImplementedException();
    }

    [Fact]
    public void Builds_plans_for_decorated_methods_including_inherited_interfaces()
    {
        var plans = MethodPlanBuilder.Build(typeof(IValid), typeof(Valid));

        Assert.Equal(
            ["Delete", "Get", "GetBase", "GetSync", "GetValueTask", "List", "Update"],
            plans.Keys.Select(m => m.Name).Order());

        var get = Assert.IsType<WritePlan>(plans[typeof(IValid).GetMethod(nameof(IValid.Get))!]);
        Assert.Equal(ReturnKind.TaskOfValue, get.ReturnKind);
        Assert.Equal(typeof(Item), get.ValueType);
        Assert.Equal(TimeSpan.FromSeconds(30), get.AbsoluteExpiration);
        Assert.Equal(TimeSpan.FromSeconds(10), get.SlidingExpiration);

        var update = Assert.IsType<ClearPlan>(plans[typeof(IValid).GetMethod(nameof(IValid.Update))!]);
        Assert.Equal(ReturnKind.Task, update.ReturnKind);
        Assert.Equal(2, update.Keys.Length);
    }

    [Fact]
    public void Expiration_defaults_to_null_when_not_set()
    {
        var plan = (WritePlan)MethodPlanBuilder.Build(typeof(IValid), typeof(Valid))[typeof(IValid).GetMethod(nameof(IValid.GetSync))!];

        Assert.Null(plan.AbsoluteExpiration);
        Assert.Null(plan.SlidingExpiration);
    }

    public interface IRenamed
    {
        Task<Item> Get(int id);
    }

    public sealed class Renamed : IRenamed
    {
        [WriteToCache("item-{itemId}")] public Task<Item> Get(int itemId) => throw new NotImplementedException();
    }

    [Fact]
    public void Key_templates_use_the_implementation_parameter_names()
    {
        Assert.Single(MethodPlanBuilder.Build(typeof(IRenamed), typeof(Renamed)));
    }

    public interface IInvalid
    {
        Task<Item> Both(int id);
        Task WriteOnTask(int id);
        void WriteOnVoid(int id);
        ValueTask WriteOnValueTask(int id);
        Task<IComparable> AbstractValue(int id);
        Task<Item> UnknownParameter(int id);
        Task<Item> NegativeExpiration(int id);
        Task ClearWithoutKeys(int id);
        Task<T> Generic<T>(int id);
        Item ByRef(ref int id);
    }

    public sealed class Invalid : IInvalid
    {
        [WriteToCache("a"), ClearFromCache("b")] public Task<Item> Both(int id) => throw new NotImplementedException();
        [WriteToCache("a")] public Task WriteOnTask(int id) => throw new NotImplementedException();
        [WriteToCache("a")] public void WriteOnVoid(int id) => throw new NotImplementedException();
        [WriteToCache("a")] public ValueTask WriteOnValueTask(int id) => throw new NotImplementedException();
        [WriteToCache("a")] public Task<IComparable> AbstractValue(int id) => throw new NotImplementedException();
        [WriteToCache("a-{nope}")] public Task<Item> UnknownParameter(int id) => throw new NotImplementedException();
        [WriteToCache("a", AbsoluteSeconds = -1)] public Task<Item> NegativeExpiration(int id) => throw new NotImplementedException();
        [ClearFromCache] public Task ClearWithoutKeys(int id) => throw new NotImplementedException();
        [WriteToCache("a")] public Task<T> Generic<T>(int id) => throw new NotImplementedException();
        [WriteToCache("a")] public Item ByRef(ref int id) => throw new NotImplementedException();
    }

    [Fact]
    public void Reports_every_violation_with_type_and_method_name()
    {
        var exception = Assert.Throws<CacheAttributeConfigurationException>(
            () => MethodPlanBuilder.Build(typeof(IInvalid), typeof(Invalid)));

        Assert.Equal(typeof(IInvalid), exception.ServiceType);
        string[] expected =
        [
            "Invalid.Both: a method can have only one cache attribute",
            "Invalid.WriteOnTask: [WriteToCache] requires a method that returns a value",
            "Invalid.WriteOnVoid: [WriteToCache] requires a method that returns a value",
            "Invalid.WriteOnValueTask: [WriteToCache] requires a method that returns a value",
            "Invalid.AbstractValue: [WriteToCache] return type 'IComparable' is abstract or an interface",
            "Invalid.UnknownParameter: key template 'a-{nope}' references unknown parameter 'nope'",
            "Invalid.NegativeExpiration: [WriteToCache] expiration seconds cannot be negative",
            "Invalid.ClearWithoutKeys: [ClearFromCache] requires at least one key template",
            "Invalid.Generic: cache attributes are not supported on generic methods",
            "Invalid.ByRef: cache attributes are not supported on methods with ref, out or in parameters",
        ];

        Assert.Equal(expected.Length, exception.Errors.Count);
        foreach (var error in expected)
        {
            Assert.Contains(exception.Errors, e => e.StartsWith(error, StringComparison.Ordinal));
            Assert.Contains(error, exception.Message);
        }
    }

    [Fact]
    public void Rejects_non_interface_services()
    {
        var exception = Assert.Throws<CacheAttributeConfigurationException>(
            () => MethodPlanBuilder.Build(typeof(Valid), typeof(Valid)));

        Assert.Contains("must be registered by interface", Assert.Single(exception.Errors));
    }
}
