namespace Rask.Values;

/// <summary>Writes and reads a <see cref="Currency" /> as its ISO 4217 code, for System.Text.Json.</summary>
internal sealed class CurrencyJson : IsoCodeJson<Currency>
{
    /// <inheritdoc />
    protected override bool TryOf(string? code, out Currency? value) => Currency.TryOf(code, out value);

    /// <inheritdoc />
    protected override string CodeOf(Currency value) => value.Code;

    /// <inheritdoc />
    protected override UnprocessableContent Refusal(string? code) => new InvalidCurrency(code);
}
