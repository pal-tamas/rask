using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Rask.Values;

/// <summary>
///     A language and its country, by name: <c>Culture.Hu</c>, <c>Culture.EnGB</c>. An app lists the ones it speaks, and each visitor
///     gets texts, dates and numbers in their own.
/// </summary>
/// <remarks>
///     <para>
///         The list stands in <c>appsettings.json</c>. The first is the default, and it also says where the app is: its
///         country's clock is the app's, on every page and in every job. A country with several zones, such as the United States, has the
///         zone named beside it.
///     </para>
///     <code lang="json">
/// {
///   "Rask": {
///     "Cultures": ["en", "hu"],
///     "TimeZone": "America/New_York"
///   }
/// }
///     </code>
///     <para>
///         A visitor gets the language they chose before, else the first of their browser's that the app speaks, else the default.
///         <c>?culture=hu</c> in an address chooses one and is remembered. The page is in that language from its first line.
///     </para>
///     <list type="table">
///         <listheader><term>For</term><description>See</description></listheader>
///         <item><term>your own texts</term><description><see href="https://rask.sh/docs/guides/translations/">translations</see></description></item>
///         <item><term>the texts of Rask: "Next", "This field is required."</term><description><see href="https://rask.sh/docs/guides/framework-strings/">the framework's own text</see></description></item>
///         <item><term>days, amounts, the order of names</term><description><see href="https://rask.sh/docs/guides/formatting/">dates, numbers and order</see></description></item>
///         <item><term>an address for each language</term><description><see href="https://rask.sh/docs/guides/url-per-language/">a URL per language</see></description></item>
///     </list>
///     <para><b>In a component</b></para>
///     <para>
///         <c>Culture</c> is the visitor's and <c>UICulture</c> the language of their texts; a component that reads one is drawn again when
///         it changes. A language written from right to left sets <c>dir</c> on the page by itself: write the layout with classes such as
///         <c>ms-4</c> and <c>text-start</c>, which turn with it.
///     </para>
///     <para><b>In the browser</b></para>
///     <para>
///         A WebAssembly app reads the list of <c>wwwroot/appsettings.json</c> when it is built, and its download grows with the first
///         language that is not English.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Writing a value for another program in the visitor's culture: <c>12,5</c> is no number there. What is read by a person follows the
///         visitor; what is read by a program is <c>CultureInfo.InvariantCulture</c>.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Rask.Core.Globalization;
///
/// public sealed partial class LanguageMenu(IRaskCulture culture) : Component
/// {
///     protected override Component? Render() =>
///         Nav[culture.Supported.Select(language =>
///             Button.Key(language.Name).OnClick(async () => await culture.Set(language.Name))[language.NativeName])];
/// }
///     ]]></code>
/// </example>
/// <page address="localization" title="Languages" group="Languages" order="1" steps="none" search="A C# web app in more than one language" />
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
