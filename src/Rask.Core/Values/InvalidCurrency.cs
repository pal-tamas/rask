using Rask.Core.Globalization;

namespace Rask.Values;

/// <summary>
///     A code ISO 4217 does not have — <c>Currency.Of("HFU")</c> — refused as an unprocessable value (422): a file's
///     line naming it stops its load with this sentence.
/// </summary>
#pragma warning disable CA1710 // named for what it says, as Rask's refusals are (contributing/api-style.md)
#pragma warning disable RCS1194 // a refusal is built from its sentence, never from a bare message
public sealed class InvalidCurrency : UnprocessableContent
#pragma warning restore RCS1194
#pragma warning restore CA1710
{
    internal InvalidCurrency(string? code) => Code = code;

    /// <summary>The code as it was given.</summary>
    public string? Code { get; }

    /// <inheritdoc />
    public override string Sentence =>
        RaskStrings.Get(RaskString.MoneyCurrencyUnknown, "\"{0}\" is no ISO 4217 currency code.", Code);
}
