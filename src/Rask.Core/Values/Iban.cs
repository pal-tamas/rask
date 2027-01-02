namespace Rask.Values;

/// <summary>
///     The base of a value object that holds an IBAN:
///     <c>public sealed partial record PayoutAccount(string Value) : Iban(Value);</c>
/// </summary>
/// <remarks>
///     <para>
///         It takes an IBAN as people type it — <c>HU42 1177 3016 1111 1018 0000 0000</c>, <c>de89370400440532013000</c>,
///         <c>IBAN AT61 1904 3002 3457 3201</c> — and keeps its electronic form: capitals, no spaces,
///         <c>HU42117730161111101800000000</c>. In Hungary (its <c>Region</c>, or the app's home region) it also takes the
///         GIRO account number Hungarians write, <c>11773016-11111018</c> or 8-8-8, and keeps it as its IBAN.
///     </para>
///     <para>
///         Each country's length and form come from SWIFT's IBAN Registry, and the check digits must hold (ISO 13616,
///         modulo 97); a Hungarian account's GIRO check digits too. A refusal says <c>RaskString.ValidationIban</c> with an
///         example of the region's, <c>Érvényes bankszámlaszámot adjon meg, pl. HU42 1177 3016 1111 1018 0000 0000.</c> in
///         Hungarian. Whether the account exists is not asked here: that is the bank's.
///     </para>
/// </remarks>
public abstract record Iban : Text
{
    // The region a domestic account number is read in: as declared, or the app's home region ("" for none).
    private readonly string _region;

    /// <summary>Keeps <paramref name="Value" /> once it is an IBAN.</summary>
    /// <param name="Value">The account number as given; the derived record's own positional parameter.</param>
    /// <param name="Region">
    ///     The country whose domestic account number is read as well as an IBAN, by its ISO 3166-1 code: <c>"HU"</c> reads
    ///     the GIRO number. Null (the default) is the app's home region: the country of its first language in
    ///     <c>Rask:Cultures</c> — never the visitor's. An IBAN of any country is taken whatever the region.
    /// </param>
    /// <param name="Message">What a text that is no IBAN is told, or null for the framework's words.</param>
    /// <param name="Required">Whether it must be filled; with <c>false</c> an empty account number is kept as <c>""</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The region is no ISO 3166-1 country.</exception>
    /// <exception cref="UnprocessableContent">The text is no IBAN.</exception>
#pragma warning disable IDE1006 // PascalCase on purpose: the declaration reads `Iban(Value, Region: "HU")`, like an attribute's named argument
    protected Iban(string Value, string? Region = null, string? Message = null, bool Required = true)
#pragma warning restore IDE1006
        : base(Value, new TextDeclared(0, 0, null, Message, true, true, false, Required, TextKind.Iban, IbanForms.RegionOf(Region)))
    {
        _region = IbanForms.RegionOf(Region);
    }

    /// <summary>The country whose domestic account number is read: as declared, or the app's home region; null for none.</summary>
    public Country? Region => Country.TryOf(_region, out var region) ? region : null;

    /// <summary>The country of the account: <c>Country.HU</c> for <c>HU42117730161111101800000000</c>; null while it is empty.</summary>
    public Country? Country => Read is { } iban ? Country.Of(IbanForms.CountryOf(iban)) : null;

    /// <summary>The account number inside the IBAN, after its prefix and check digits: <c>117730161111101800000000</c>.</summary>
    public string Bban => Read is { } iban ? IbanForms.BbanOf(iban) : "";

    /// <summary>The bank identifier where the registry places one: <c>117</c> for a Hungarian account; "" for none.</summary>
    public string Bank => Read is { } iban ? IbanForms.BankOf(iban) : "";

    /// <summary>The branch identifier where the registry places one: <c>7301</c> for a Hungarian account; "" for none.</summary>
    public string Branch => Read is { } iban ? IbanForms.BranchOf(iban) : "";

    /// <summary>
    ///     The national account part: a Hungarian account as its GIRO number, <c>11773016-11111018</c> (8-8-8 where the
    ///     last 8 digits are not zeros); any other as its <see cref="Bban" />.
    /// </summary>
    public string Domestic => Read is { } iban ? IbanForms.Domestic(iban) : Value;

    // Whether its country has a written form of its own that Rask knows (Hungary's GIRO number), which a reader of that
    // region is shown in place of the IBAN; elsewhere the national account part is no form people write.
    internal bool HasDomesticForm => Read is { } iban && IbanForms.CountryOf(iban) is "HU";

    /// <summary>The IBAN in print form, in groups of four: <c>HU42 1177 3016 1111 1018 0000 0000</c>.</summary>
    public string Grouped => Read is { } iban ? IbanForms.Grouped(iban) : Value;

    // The IBAN the value is: what was kept, or — for a row stored before it was kept so, which a load does not check
    // again (a GIRO number, an IBAN with spaces) — what it is read as now; null for an empty or unreadable one.
    private string? Read => Value.Length == 0 ? null : IbanForms.Stored(Value, _region);
}
