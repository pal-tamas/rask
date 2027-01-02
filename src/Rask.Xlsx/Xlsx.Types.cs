using System.Collections;

namespace Rask.Xlsx;

public static partial class Xlsx
{
    /// <summary>
    ///     A moment shown as <c>yyyy.mm.dd hh:mm</c>; what it holds is a local time (of <see cref="Clock.Zone" />), written as it is. A UTC
    ///     instant (a <see cref="DateTimeOffset" />, a <see cref="DateTime" />) given to a cell as itself is written in
    ///     <see cref="Clock.Zone" /> instead.
    /// </summary>
    public readonly struct Moment(DateTime local)
    {
        /// <summary>The local time, as the clocks of the app's zone (<see cref="Clock.Zone" />) show it.</summary>
        public DateTime Local { get; } = local;
    }

    /// <summary>A moment shown as its day only, <c>yyyy.mm.dd</c>; the cell still holds the time of day.</summary>
    public readonly struct Day(DateTime local)
    {
        /// <summary>The local time; the day is what shows.</summary>
        public DateTime Local { get; } = local;
    }

    /// <summary>A cell in bold: what a row that sums others up is written in.</summary>
    public readonly struct Strong(object? value)
    {
        /// <summary>What is written in bold.</summary>
        public object? Value { get; } = value;
    }

    /// <summary>
    ///     A cell Excel works out itself, in bold - a sum that follows what is filtered: the formula as Excel's own
    ///     language writes it (<c>SUBTOTAL(9,D3:D12)</c>), and what it comes to now, for whatever opens the file without working it out.
    /// </summary>
    public readonly struct Formula(string text, decimal now, bool whole = false)
    {
        /// <summary>The formula as Excel writes it, without the leading <c>=</c>.</summary>
        public string Text { get; } = text;

        /// <summary>What it comes to now.</summary>
        public decimal Now { get; } = now;

        /// <summary>Whether it is shown as a whole number rather than an amount.</summary>
        public bool Whole { get; } = whole;
    }

    /// <summary>In the row that sums a sheet up: the sum of its column, as a formula that follows what a filter leaves.</summary>
    public readonly struct Sum;

    /// <summary>
    ///     A row folded beneath the last row that is none: Excel shows it when that row's plus is pressed
    ///     (or the 2 at the sheet's corner, for all of them), and hides it again at the minus.
    /// </summary>
    public sealed class Folded(IReadOnlyList<object?> cells) : IReadOnlyList<object?>
    {
        /// <inheritdoc />
        public object? this[int index] => cells[index];

        /// <inheritdoc />
        public int Count => cells.Count;

        /// <inheritdoc />
        public IEnumerator<object?> GetEnumerator() => cells.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
