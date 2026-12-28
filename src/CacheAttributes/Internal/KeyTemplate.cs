using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace CacheAttributes.Internal;

/// <summary>
/// A cache key template such as <c>"orders-{query.CustomerId}-{page}"</c>, parsed and bound to a
/// method's parameters once so that resolving a key per call needs no parsing or name lookups.
/// </summary>
internal sealed class KeyTemplate
{
    private readonly Segment[] _segments;

    private KeyTemplate(string template, Segment[] segments)
    {
        Template = template;
        _segments = segments;
    }

    public string Template { get; }

    /// <summary>
    /// Parses <paramref name="template"/> and binds its placeholders to <paramref name="parameters"/>.
    /// Returns null and appends to <paramref name="errors"/> when the template is invalid.
    /// </summary>
    public static KeyTemplate? Parse(string? template, ParameterInfo[] parameters, ICollection<string> errors)
    {
        if (string.IsNullOrEmpty(template))
        {
            errors.Add("key template is empty");
            return null;
        }

        var segments = new List<Segment>();
        var errorCount = errors.Count;
        var literalStart = 0;

        for (var i = 0; i < template.Length; i++)
        {
            if (template[i] == '}')
            {
                errors.Add($"key template '{template}' has an unmatched '}}' at position {i}");
                return null;
            }

            if (template[i] != '{') continue;

            var end = template.IndexOfAny(['{', '}'], i + 1);
            if (end < 0 || template[end] == '{')
            {
                errors.Add($"key template '{template}' has an unclosed '{{' at position {i}");
                return null;
            }

            if (i > literalStart) segments.Add(Segment.Literal(template[literalStart..i]));

            var placeholder = Bind(template, template[(i + 1)..end], parameters, errors);
            if (placeholder is not null) segments.Add(placeholder);

            i = end;
            literalStart = end + 1;
        }

        if (literalStart < template.Length) segments.Add(Segment.Literal(template[literalStart..]));

        return errors.Count == errorCount ? new KeyTemplate(template, [.. segments]) : null;
    }

    /// <summary>Resolves the key, throwing <see cref="ArgumentException"/> when a placeholder is null.</summary>
    public string Resolve(object?[] arguments) =>
        TryResolve(arguments, out var key, out var nullPlaceholder)
            ? key
            : throw new ArgumentException(NullPlaceholderMessage(nullPlaceholder));

    /// <summary>Resolves the key, reporting the first placeholder that resolved to null instead of throwing.</summary>
    public bool TryResolve(
        object?[] arguments,
        [NotNullWhen(true)] out string? key,
        [NotNullWhen(false)] out string? nullPlaceholder)
    {
        var builder = new StringBuilder();

        foreach (var segment in _segments)
        {
            if (segment.Text is { } literal)
            {
                builder.Append(literal);
                continue;
            }

            var value = segment.Evaluate(arguments);
            var text = value is IFormattable formattable
                ? formattable.ToString(null, CultureInfo.InvariantCulture)
                : value?.ToString();

            if (text is null)
            {
                key = null;
                nullPlaceholder = segment.Placeholder!;
                return false;
            }

            builder.Append(text);
        }

        key = builder.ToString();
        nullPlaceholder = null;
        return true;
    }

    public string NullPlaceholderMessage(string placeholder) =>
        $"Cache key placeholder '{{{placeholder}}}' in '{Template}' resolved to null.";

    private static Segment? Bind(string template, string placeholder, ParameterInfo[] parameters, ICollection<string> errors)
    {
        var path = placeholder.Split('.');
        if (Array.Exists(path, string.IsNullOrEmpty))
        {
            errors.Add($"key template '{template}' has an invalid placeholder '{{{placeholder}}}'");
            return null;
        }

        var parameter = Array.Find(parameters, p => p.Name == path[0]);
        if (parameter is null)
        {
            errors.Add($"key template '{template}' references unknown parameter '{path[0]}'");
            return null;
        }

        var type = parameter.ParameterType;
        var properties = new PropertyInfo[path.Length - 1];

        for (var i = 1; i < path.Length; i++)
        {
            var property = type.GetProperty(path[i], BindingFlags.Public | BindingFlags.Instance);
            if (property is null || property.GetIndexParameters().Length > 0 || property.GetMethod is null)
            {
                errors.Add($"key template '{template}': type '{type.Name}' has no readable public property '{path[i]}'");
                return null;
            }

            properties[i - 1] = property;
            type = property.PropertyType;
        }

        return Segment.Bound(placeholder, parameter.Position, properties);
    }

    /// <summary>Either literal <see cref="Text"/> or a placeholder bound to a parameter and property path.</summary>
    private sealed record Segment(string? Text, string? Placeholder, int ParameterIndex, PropertyInfo[] Properties)
    {
        public static Segment Literal(string text) => new(text, null, -1, []);

        public static Segment Bound(string placeholder, int parameterIndex, PropertyInfo[] properties) =>
            new(null, placeholder, parameterIndex, properties);

        public object? Evaluate(object?[] arguments)
        {
            var value = arguments[ParameterIndex];

            foreach (var property in Properties)
            {
                if (value is null) return null;
                value = property.GetValue(value);
            }

            return value;
        }
    }
}
