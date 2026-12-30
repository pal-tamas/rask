using Rask.Values;

namespace Rask.Core.Globalization;

/// <summary>
///     An address for each language, so that a search engine finds every page in each: <c>/rolunk</c> in the first language of the app,
///     <c>/en/rolunk</c> in English.
/// </summary>
/// <remarks>
///     <para>
///         One setting turns it on; the pages stay as they are. The address then decides the language, whatever the visitor's browser says.
///         Only a visitor to <c>/</c> is sent to their own.
///     </para>
///     <code lang="json">
/// { "Rask": { "Cultures": { "SupportedCultures": ["hu", "en", "de"], "UrlPrefix": true } } }
///     </code>
///     <para>
///         A link of <c>Routes</c> stays in the language of the page it is on. Each page names its other languages for search engines by
///         itself, and so does the sitemap of <see href="https://rask.sh/docs/guides/prerendering/">pages written at publish</see>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         A menu that calls <c>IRaskCulture.Set</c> here. The address would say one language and the page another: link to the page in the
///         other language with <c>route.In("en")</c>.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class LanguageLinks(RouteState route) : Component
/// {
///     protected override Component? Render() =>
///         Nav[A.Href(route.In("hu"))["Magyar"], A.Href(route.In("en"))["English"]];
/// }
///     ]]></code>
/// </example>
/// <settings section="Rask:Cultures" page="localization" says="the languages of the app, the first being its own" />
/// <page address="url-per-language" title="An address per language" group="Languages" order="5" steps="none" search="One URL per language with hreflang in C#" />
public sealed class RaskCultureOptions : IAppLanguageSource
{
    /// <summary>
    ///     The languages this app ships: <c>c.SupportedCultures.Add(Culture.Hu)</c>. <b>The first is the default</b> that
    ///     negotiation falls back to. Empty (the default) turns culture support off.
    /// </summary>
    /// <remarks>
    ///     Each must be one the app carries CLDR data for — named in code (<c>Culture.Hu</c>), in <c>Rask:Cultures</c>, or in
    ///     <c>&lt;RaskCldrLanguages&gt;</c> — or the app's start fails, naming it.
    /// </remarks>
    public IList<Culture> SupportedCultures { get; } = [];

    /// <summary>
    ///     The languages the <em>UI text</em> is available in, when that differs from the set of
    ///     languages whose date and number formats you support. <c>null</c> (the default) means the same
    ///     list as <see cref="SupportedCultures" />, which is what most apps want.
    /// </summary>
    public IList<Culture>? SupportedUICultures { get; set; }

    /// <summary>
    ///     The culture used when negotiation finds nothing. <c>null</c> (the default) means the first
    ///     entry of <see cref="SupportedCultures" />.
    /// </summary>
    public Culture? DefaultCulture { get; set; }

    /// <summary>
    ///     Whether every page has a URL per language: the default language at the root (<c>/</c>,
    ///     <c>/about</c>) and each other one under its tag (<c>/en</c>, <c>/en/about</c>). Default <c>false</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         <b>The URL then decides the language</b>, and nothing renegotiates it: a deep link opens in the
    ///         language it names, whatever the visitor's cookie or browser says. Negotiation (query, cookie,
    ///         browser) only sends a first visit to the bare root on to its language's root.
    ///     </para>
    ///     <para>
    ///         Generated links keep the language of the page they are on — <c>Routes.About()</c> on
    ///         <c>/en/contact</c> is <c>/en/about</c> — and a language switcher asks for another with
    ///         <c>.In("de")</c>, or for the page being shown in it with <c>route.In("de")</c>. Both hosts:
    ///         a Server app serves each page with a <c>canonical</c> and <c>hreflang</c> alternates in its head,
    ///         and a prerendered WebAssembly app writes every page once per language, with them in each page and
    ///         in the sitemap. The slug is the same in every language.
    ///     </para>
    /// </remarks>
    public bool UrlPrefix { get; set; }

    /// <summary>Whether <c>?culture=</c> in the URL may override the stored preference. Default <c>true</c>.</summary>
    /// <remarks>
    ///     On so that a link can carry a language — which is what makes a culture switcher shareable and
    ///     a support request reproducible. It is an override for one request, not a stored preference,
    ///     unless the host chooses to persist it.
    /// </remarks>
    public bool UseQueryString { get; set; } = true;

    /// <summary>The query-string key read when <see cref="UseQueryString" /> is on. Default <c>"culture"</c>.</summary>
    public string QueryKey { get; set; } = "culture";

    /// <summary>Whether an explicit choice is remembered in a cookie. Default <c>true</c>.</summary>
    public bool UseCookie { get; set; } = true;

    /// <summary>
    ///     The cookie that carries the choice. Defaults to ASP.NET's own
    ///     <c>.AspNetCore.Culture</c>, in ASP.NET's own <c>c=..|uic=..</c> format.
    /// </summary>
    /// <remarks>
    ///     Matching the framework cookie rather than inventing <c>.Rask.Culture</c> is deliberate. A Rask
    ///     app that shares a host with MVC or Razor Pages, or that also calls
    ///     <c>app.UseRequestLocalization()</c>, then agrees with them for free instead of holding two
    ///     disagreeing preferences. The cookie is intentionally readable from JavaScript — the WASM host
    ///     reads it before the runtime boots, to stamp <c>lang</c> on the document — so it must never
    ///     carry anything but a language tag.
    /// </remarks>
    public string CookieName { get; set; } = ".AspNetCore.Culture";

    /// <summary>How long the preference cookie lives. Default one year.</summary>
    public int CookieMaxAgeDays { get; set; } = 365;

    /// <summary>
    ///     Whether the visitor's own preference (<c>Accept-Language</c> on the server,
    ///     <c>navigator.languages</c> in the browser) is consulted. Default <c>true</c>.
    /// </summary>
    public bool UseClientPreference { get; set; } = true;

    /// <summary>The app's own language, which its text is ordered in: the default, else the first, else English.</summary>
    string IAppLanguageSource.AppLanguage =>
        DefaultCulture?.Tag ?? SupportedCultures.FirstOrDefault()?.Tag ?? AppLanguage.Unconfigured;

}
