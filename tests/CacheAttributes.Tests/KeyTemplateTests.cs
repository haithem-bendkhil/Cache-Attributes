using System.Globalization;
using System.Reflection;
using CacheAttributes.Internal;

namespace CacheAttributes.Tests;

public class KeyTemplateTests
{
    private sealed record Customer(string? Name, Address? Address);

    private sealed record Address(string City);

    private sealed record Query(int Page, Customer? Customer, decimal MinPrice, DateTime Since);

    private static void Method(int id, string? name, Query query) { }

    private static readonly ParameterInfo[] Parameters =
        typeof(KeyTemplateTests).GetMethod(nameof(Method), BindingFlags.NonPublic | BindingFlags.Static)!.GetParameters();

    private static KeyTemplate Parse(string template)
    {
        var errors = new List<string>();
        var parsed = KeyTemplate.Parse(template, Parameters, errors);
        Assert.Empty(errors);
        return parsed!;
    }

    private static string ParseError(string? template)
    {
        var errors = new List<string>();
        Assert.Null(KeyTemplate.Parse(template, Parameters, errors));
        return Assert.Single(errors);
    }

    private static readonly Query SampleQuery =
        new(2, new Customer("Ada", new Address("Tunis")), 12.5m, new DateTime(2026, 1, 31, 0, 0, 0, DateTimeKind.Utc));

    [Theory]
    [InlineData("products", "products")]
    [InlineData("product-{id}", "product-7")]
    [InlineData("{id}", "7")]
    [InlineData("{name}:{id}", "bob:7")]
    [InlineData("p-{query.Page}-{query.Customer.Name}", "p-2-Ada")]
    [InlineData("city-{query.Customer.Address.City}", "city-Tunis")]
    public void Resolves_literals_and_placeholders(string template, string expected)
    {
        Assert.Equal(expected, Parse(template).Resolve([7, "bob", SampleQuery]));
    }

    [Fact]
    public void Formats_values_with_the_invariant_culture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
        try
        {
            Assert.Equal("12.5|01/31/2026 00:00:00",
                Parse("{query.MinPrice}|{query.Since}").Resolve([1, null, SampleQuery]));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("user-{name}", "name")]
    [InlineData("c-{query.Customer.Name}", "query.Customer.Name")]
    [InlineData("c-{query.Customer.Address.City}", "query.Customer.Address.City")]
    public void Null_placeholder_throws_or_is_reported(string template, string placeholder)
    {
        var query = SampleQuery with { Customer = new Customer(null, null) };
        var parsed = Parse(template);

        var exception = Assert.Throws<ArgumentException>(() => parsed.Resolve([1, null, query]));
        Assert.Contains($"{{{placeholder}}}", exception.Message);

        Assert.False(parsed.TryResolve([1, null, query], out _, out var reported));
        Assert.Equal(placeholder, reported);
    }

    [Theory]
    [InlineData(null, "empty")]
    [InlineData("", "empty")]
    [InlineData("a-{id", "unclosed")]
    [InlineData("a-{id{name}}", "unclosed")]
    [InlineData("a-id}", "unmatched")]
    [InlineData("a-{}", "invalid placeholder")]
    [InlineData("a-{query.}", "invalid placeholder")]
    [InlineData("a-{.Page}", "invalid placeholder")]
    [InlineData("a-{missing}", "unknown parameter 'missing'")]
    [InlineData("a-{query.Nope}", "no readable public property 'Nope'")]
    [InlineData("a-{query.Customer.Nope}", "no readable public property 'Nope'")]
    public void Rejects_invalid_templates(string? template, string expectedError)
    {
        Assert.Contains(expectedError, ParseError(template));
    }

    [Fact]
    public void Reports_every_invalid_placeholder()
    {
        var errors = new List<string>();

        Assert.Null(KeyTemplate.Parse("{a}-{b}", Parameters, errors));
        Assert.Equal(2, errors.Count);
    }
}
