using System.Collections.Concurrent;
using System.Globalization;
using Rask.Core.Globalization;

namespace Rask;

/// <summary>
///     The order a language puts text in, for a list already in memory: <c>names.Order(TextOrder.App)</c>,
///     <c>rows.OrderBy(r =&gt; r.Name, TextOrder.In("de"))</c>. Hungarian puts <c>Á</c> with <c>A</c>, <c>Cs</c> after
///     <c>Cu</c>, and <c>Ö</c> after every <c>O</c> — where an ordinal sort puts every accented letter after <c>Z</c>.
/// </summary>
/// <remarks>
///     <para>
///         Case does not change the order; accents do, after the letters. Nothing needs saying for the app's own
///         language: the database orders every text column in it, and the process's default culture is it, so a bare
///         <c>OrderBy(r =&gt; r.Name)</c> in memory is in it too. This is for an order the app names on purpose —
///         <see cref="Current" />, the visitor's, or <see cref="In" />, any language's.
///     </para>
///     <para>
///         It needs the runtime's culture data: a browser app ships it once <c>Rask:Cultures</c> names a language that is
///         not English, and without it every language orders as the invariant culture does.
///     </para>
/// </remarks>
public static class TextOrder
{
    private static readonly ConcurrentDictionary<string, StringComparer> Comparers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The app's own language's order (<see cref="RaskCulture.App" />) — the one its database orders text in.</summary>
    public static StringComparer App => For(RaskCulture.App);

    /// <summary>
    ///     The visitor's language's order — and a declaration, as <c>Culture</c> is, that the component being rendered
    ///     depends on their culture.
    /// </summary>
    public static StringComparer Current => For(RaskCulture.Current);

    /// <summary>The order of the language <paramref name="culture" /> names: <c>TextOrder.In("hu")</c>.</summary>
    /// <param name="culture">A BCP&#160;47 tag — <c>"hu"</c>, <c>"hu-HU"</c>.</param>
    /// <returns>A comparer that orders text as that language does, whatever the case.</returns>
    public static StringComparer In(string culture)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(culture);
        return For(CultureInfo.GetCultureInfo(culture));
    }

    private static StringComparer For(CultureInfo culture) =>
        Comparers.GetOrAdd(culture.Name, static (_, c) => c.CompareInfo.GetStringComparer(TextComparison.Options), culture);
}
