namespace Rask.Values;

/// <summary>
///     The base of a value object that holds an EU VAT-area tax number — an EU-27 member state's, or Northern
///     Ireland's (<c>XI</c>):
///     <c>public sealed partial record CompanyTaxNumber(string Value) : TaxNumber(Value);</c>
/// </summary>
/// <remarks>
///     <para>
///         It takes what people type — <c>12345676-2-41</c>, the 8-digit törzsszám <c>12345676</c>, the community form
///         <c>HU12345676</c>, <c>ATU 135 856 27</c> — and keeps the country and the full national number, compacted:
///         <c>HU12345676241</c>, <c>HU12345676</c>, <c>ATU13585627</c>. A number with no country prefix is of the
///         <c>Region</c> it is declared with; one with an EU-27 prefix (<c>EL</c> for Greece) or <c>XI</c> is of that
///         country; <c>GB</c> is none.
///     </para>
///     <para>
///         Its form and check digits are checked as the country issues them, ported from stdnum-js (MIT): a Hungarian
///         one's törzsszám check digit (weights 9-7-3-1), and on the 11-digit adószám its ÁFA code (1-5) and the code of
///         its tax directorate. A refusal says <c>RaskString.ValidationTaxNumber</c> with an example of the region's,
///         <c>Érvényes adószámot adjon meg, pl. 12345676-2-41.</c> in Hungarian. Whether the number is registered is
///         not asked here: that is VIES, online.
///     </para>
/// </remarks>
public abstract record TaxNumber : Text
{
    // The region a number with no prefix is of: as declared, or the app's home region.
    private readonly string _region;

    /// <summary>Keeps <paramref name="Value" /> once it is a tax number of an EU-27 member state or of Northern Ireland (XI).</summary>
    /// <param name="Value">The number as given; the derived record's own positional parameter.</param>
    /// <param name="Region">
    ///     The country a number typed without a prefix is of, by its ISO 3166-1 code: <c>"HU"</c>, <c>"AT"</c>,
    ///     <c>"GR"</c>. Null (the default) is the app's home region: the country of its first language in
    ///     <c>Rask:Cultures</c> (<c>"hu-HU"</c>, or <c>"hu"</c> by CLDR's likely subtags, is HU) — never the visitor's,
    ///     so what a stored number means does not change with the language a reader picks.
    /// </param>
    /// <param name="Message">What a text that is no tax number is told, or null for the framework's words.</param>
    /// <param name="Required">Whether it must be filled; with <c>false</c> an empty number is kept as <c>""</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The region is no EU-27 member state and not XI, or none is declared and the app's home region is none.</exception>
    /// <exception cref="UnprocessableContent">The text is no tax number.</exception>
#pragma warning disable IDE1006 // PascalCase on purpose: the declaration reads `TaxNumber(Value, Region: "AT")`, like an attribute's named argument
    protected TaxNumber(string Value, string? Region = null, string? Message = null, bool Required = true)
#pragma warning restore IDE1006
        : base(Value, new TextDeclared(0, 0, null, Message, true, true, false, Required, TextKind.TaxNumber, TaxNumberForms.RegionOf(Region)))
    {
        _region = TaxNumberForms.RegionOf(Region);
    }

    /// <summary>The country a number typed without a prefix is of: as declared, or the app's home region.</summary>
    public Country Region => Country.Of(_region);

    /// <summary>The country that issued it: <c>Country.HU</c> for <c>HU12345676241</c>, <c>Country.GR</c> for <c>EL023456780</c>.</summary>
    public Country Country => Country.TryOf(TaxNumberForms.CountryOf(Value, _region), out var country) ? country : Region;

    /// <summary>The national number, compacted, without its country: <c>12345676241</c>.</summary>
    public string National => TaxNumberForms.NationalOf(Value, _region);

    /// <summary>
    ///     The number as its own country writes it: a Hungarian adószám as <c>12345676-2-41</c> (a törzsszám alone as
    ///     its 8 digits), any other as its national number.
    /// </summary>
    public string Domestic => Value.Length == 0 ? "" : TaxNumberForms.Domestic(Value, _region);

    /// <summary>
    ///     The community VAT number VIES and an EU invoice name: the VAT prefix and the national number — <c>HU12345676</c>
    ///     (a Hungarian one's first 8 digits), <c>EL023456780</c>, <c>ATU13585627</c>.
    /// </summary>
    public string Community => Value.Length == 0 ? "" : TaxNumberForms.Community(Value, _region);
}
