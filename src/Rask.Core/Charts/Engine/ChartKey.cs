using System.Globalization;

namespace Rask.Core;

/// <summary>What a part reads of a row, and what it is called: recharts' <c>dataKey</c>. A part makes it of <c>(Row r) =&gt; r.Desktop</c>, whose name is <c>desktop</c>.</summary>
public sealed class ChartKey
{
    /// <summary>The row itself, where rows are bare numbers.</summary>
    internal static readonly ChartKey Row = new("value", static row => row);

    internal ChartKey(string name, Func<object?, object?> read) => (Name, Read) = (name, read);

    /// <summary>A word of the config itself, whatever the row is.</summary>
    internal static ChartKey Word(string word) => new(word, _ => word);

    /// <summary>What a row says there, where that is words.</summary>
    internal string? In(object? row) => row is null ? null : Read(row) as string;

    internal static ChartKey Of<TRow, TValue>(Func<TRow, TValue> read, string? said)
    {
        ArgumentNullException.ThrowIfNull(read);
        return new(Named(said), row => read((TRow)row!));
    }

    /// <summary>What it is called: in the config, among the tooltip's names, in <c>--color-desktop</c>.</summary>
    public string Name { get; }

    internal Func<object?, object?> Read { get; }

    internal double? Number(object? row) => Read(row) switch
    {
        null => null,
        double number => number,
        IConvertible number and not string => Convert.ToDouble(number, CultureInfo.InvariantCulture),
        _ => null,
    };

    /// <summary>The member's own name, as JavaScript spells it: <c>(Row r) =&gt; r.TotalSales</c> is <c>totalSales</c>.</summary>
    internal static string Named(string? selector)
    {
        var end = (selector ?? "").TrimEnd(' ', '!', ')', '?');
        var from = end.Length;
        while (from > 0 && (char.IsLetterOrDigit(end[from - 1]) || end[from - 1] == '_'))
        {
            from--;
        }

        return end[from..] is { Length: > 0 } name ? char.ToLowerInvariant(name[0]) + name[1..] : "value";
    }
}
