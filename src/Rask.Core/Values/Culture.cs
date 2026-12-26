using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Rask.Values;

/// <summary>
///     A language an app speaks, by its BCP&#160;47 tag as Unicode CLDR names it: <c>Culture.Hu</c>, <c>Culture.En</c>,
///     <c>Culture.EnGB</c>, <c>Culture.PtBR</c>, <c>Culture.ZhHant</c> — the language capitalised, then its script or region
///     as BCP&#160;47 writes it, with no dash — or <c>Culture.Of("en-GB")</c> for a tag read from a file.
/// </summary>
/// <remarks>
///     <para>
///         Every culture is one of the generated members: each locale of the languages CLDR covers, and the one each of them
///         means by default (<c>en-US</c>, <c>hu-HU</c>). A tag is checked as it is named — <c>Culture.Hn</c> does not
///         compile — and <see cref="Of(string)" /> refuses one CLDR has no data for with <see cref="InvalidCulture" />.
///         Followed daily from CLDR (<c>scripts/upstream/cldr-money.py</c>).
///     </para>
///     <para>
///         Naming one in code is also what carries its language's CLDR data into the app: the Rask source generator finds
///         <c>Culture.Hu</c> and embeds Hungarian's country and currency names, lists and relative times into the assembly
///         that names it. System.Text.Json and a configuration file write it as its tag, <c>"en-GB"</c>.
///     </para>
/// </remarks>
[System.Text.Json.Serialization.JsonConverter(typeof(CultureJson))]
[TypeConverter(typeof(CultureConverter))]
public sealed partial record Culture : IParsable<Culture>, IFormatProvider
{
    // The culture each .NET culture a page formats with is, read once per CultureInfo: see Of(CultureInfo).
    private static readonly ConditionalWeakTable<CultureInfo, Culture> Read = [];

    // The .NET culture this one formats with, when it was read from one (Of(CultureInfo)); null for a named member.
    private readonly CultureInfo? _info;

    private Culture(string tag)
    {
        Tag = tag;
        var dash = tag.IndexOf('-', StringComparison.Ordinal);
        Language = dash < 0 ? tag : tag[..dash];
    }

    private Culture(Culture named, CultureInfo info)
        : this(named.Tag)
    {
        _info = info;
    }

    /// <summary>The BCP&#160;47 tag, as CLDR writes it: <c>"en-GB"</c>, <c>"zh-Hant"</c>, <c>"hu"</c>.</summary>
    public string Tag { get; }

    /// <summary>The language alone: <c>"en"</c> for <c>en-GB</c>, <c>"zh"</c> for <c>zh-Hant</c>.</summary>
    public string Language { get; }

    /// <summary>
    ///     The .NET culture of the tag, for what takes a <see cref="CultureInfo" />: <c>Culture.Hu.Info</c> is
    ///     <c>CultureInfo.GetCultureInfo("hu")</c>. A component's <c>Culture</c> answers the very culture the page formats
    ///     with — <c>en</c>'s main country's, <c>en-US</c>, and in a browser app without ICU Rask's own US English.
    /// </summary>
    /// <exception cref="CultureNotFoundException">The runtime carries no culture data (invariant globalization).</exception>
    public CultureInfo Info => _info ?? CultureInfo.GetCultureInfo(Tag);

    /// <summary>
    ///     The formatting <see cref="Info" /> answers, so a culture is passed where .NET asks for an
    ///     <see cref="IFormatProvider" />: <c>total.ToString("C", Culture.Hu)</c>, <c>string.Format(Culture, …)</c>.
    /// </summary>
    /// <param name="formatType">The format object asked for, as <see cref="CultureInfo.GetFormat(Type)" /> takes it.</param>
    /// <returns><see cref="Info" />'s answer: its <see cref="NumberFormatInfo" />, <see cref="DateTimeFormatInfo" />, or null.</returns>
    /// <exception cref="CultureNotFoundException">The runtime carries no culture data (invariant globalization).</exception>
    public object? GetFormat(Type? formatType) => Info.GetFormat(formatType);

    /// <summary>The member that names it: <c>EnGB</c> for <c>en-GB</c>, <c>BeTarask</c> for <c>be-tarask</c>.</summary>
    internal string MemberName =>
        string.Concat(Tag.Split('-').Select(static (part, at) =>
            at == 0 || part.All(char.IsLower) ? char.ToUpperInvariant(part[0]) + part[1..] : part));

    /// <summary>Every culture CLDR has data for.</summary>
    public static IEnumerable<Culture> SupportedValues => ByTag.Values;

    /// <summary>The culture of <paramref name="tag" />, in any letter case: <c>"en-GB"</c>, <c>"EN-gb"</c>, <c>"hu"</c>.</summary>
    /// <param name="tag">The BCP&#160;47 tag.</param>
    /// <returns>The culture.</returns>
    /// <exception cref="InvalidCulture">CLDR has no such culture.</exception>
    public static Culture Of(string tag) =>
        TryOf(tag, out var culture) ? culture : throw new InvalidCulture(tag);

    /// <summary>The culture of <paramref name="tag" />, or false when CLDR has no such culture.</summary>
    /// <param name="tag">The BCP&#160;47 tag, in any letter case, surrounding spaces ignored.</param>
    /// <param name="culture">The culture, when there is one.</param>
    /// <returns>Whether there is one.</returns>
    public static bool TryOf([NotNullWhen(true)] string? tag, [NotNullWhen(true)] out Culture? culture)
    {
        culture = null;
        return tag is not null && ByTag.TryGetValue(tag.Trim(), out culture);
    }

    /// <summary>
    ///     The culture <paramref name="info" /> is, carrying it as its <see cref="Info" />: the member of its name (<c>hu-HU</c>
    ///     is <c>Culture.HuHU</c>), else of the nearest parent CLDR has (.NET's <c>zh-CN</c> is <c>zh-Hans</c>), else
    ///     English — the invariant culture and one CLDR has no data for read as English, which is what they write.
    /// </summary>
    /// <param name="info">The .NET culture, as a page formats with it.</param>
    /// <returns>The culture, read once per <paramref name="info" />.</returns>
    internal static Culture Of(CultureInfo info) =>
        Read.GetValue(info, static read => new Culture(Named(read), read));

    private static Culture Named(CultureInfo info)
    {
        for (var at = info; at.Name.Length > 0; at = at.Parent)
        {
            if (ByTag.TryGetValue(at.Name, out var named))
            {
                return named;
            }
        }

        return En;
    }

    /// <inheritdoc cref="Of(string)" />
    public static Culture Parse(string s, IFormatProvider? provider) => Of(s);

    /// <inheritdoc />
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out Culture result) =>
        TryOf(s, out result);

    /// <summary>Two cultures are one when their tags are.</summary>
    /// <param name="other">The other culture.</param>
    /// <returns>Whether they are the same culture.</returns>
    public bool Equals(Culture? other) => other is not null && string.Equals(Tag, other.Tag, StringComparison.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Tag);

    /// <summary>The BCP&#160;47 tag: <c>en-GB</c>.</summary>
    /// <returns>The tag.</returns>
    public override string ToString() => Tag;
}
