using System.Globalization;

namespace Rask.Core;

/// <summary>One element of a chart's drawing, before it is a component: its tag, its attributes, and what stands in it, elements, words or what a page drew itself.</summary>
internal sealed class ChartNode(string tag, string? look = null)
{
    private readonly List<(string Name, string Value)> _attributes = [];

    internal string Tag { get; } = tag;

    internal string? Class { get; private set; } = look;

    internal IReadOnlyList<(string Name, string Value)> Attributes => _attributes;

    internal List<object> Children { get; } = [];

    /// <summary>An attribute, which is not there without a value. Said twice, the last one holds.</summary>
    internal ChartNode With(string name, string? value)
    {
        if (value is not null)
        {
            _attributes.RemoveAll(a => string.Equals(a.Name, name, StringComparison.Ordinal));
            _attributes.Add((name, value));
        }

        return this;
    }

    internal ChartNode With(string name, double value) => With(name, Number(value));

    internal ChartNode With(IEnumerable<(string Name, string Value)> all)
    {
        foreach (var (name, value) in all)
        {
            _ = With(name, value);
        }

        return this;
    }

    internal ChartNode Called(string? look)
    {
        if (look is not null)
        {
            Class = Class is null ? look : Class + " " + look;
        }

        return this;
    }

    internal ChartNode Add(params ReadOnlySpan<object?> children)
    {
        foreach (var child in children)
        {
            if (child is not null)
            {
                Children.Add(child);
            }
        }

        return this;
    }

    /// <summary>A number as JavaScript writes it.</summary>
    internal static string Number(double value) => (value == 0 ? 0 : value).ToString("R", CultureInfo.InvariantCulture);
}
