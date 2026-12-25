namespace Rask.Values;

/// <summary>Writes and reads a <see cref="Country" /> as its ISO 3166-1 code, for System.Text.Json.</summary>
internal sealed class CountryJson : IsoCodeJson<Country>
{
    /// <inheritdoc />
    protected override bool TryOf(string? code, out Country? value) => Country.TryOf(code, out value);

    /// <inheritdoc />
    protected override string CodeOf(Country value) => value.Code;

    /// <inheritdoc />
    protected override UnprocessableContent Refusal(string? code) => new InvalidCountry(code);
}
