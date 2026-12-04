using Rask.Core.Globalization;

namespace Rask.Values;

/// <summary>
///     Two amounts of two currencies counted together — <c>euros + forints</c>, or a <see cref="Pricing" /> of a gross
///     and a net in two — refused as a conflict (409): a business answer with its sentence, never retried.
/// </summary>
#pragma warning disable CA1710 // named for what it says, as Rask's refusals are (docs/api-style.md)
public sealed class CurrencyMismatch : Conflict
#pragma warning restore CA1710
{
    internal CurrencyMismatch(Currency first, Currency second)
    {
        First = first;
        Second = second;
    }

    /// <summary>The currency of the first amount.</summary>
    public Currency First { get; }

    /// <summary>The currency of the second.</summary>
    public Currency Second { get; }

    /// <inheritdoc />
    public override string Sentence =>
        RaskStrings.Get(RaskString.MoneyCurrencyMismatch, "{0} and {1} cannot be counted together.", First.Code, Second.Code);
}
