using System.Globalization;
using Rask.Core.Live;
using Rask.Values;

namespace Rask.Core.Globalization;

/// <summary>
///     The culture in effect right now, for code that is not a component — a helper, a formatter, a
///     library type like a date picker.
/// </summary>
/// <remarks>
///     <para>
///         <b>Reading <see cref="Current" /> marks the component being rendered as depending on the
///         culture</b>, which permanently opts it out of the clean-subtree render cache. That is the
///         point of routing every read through here rather than letting callers touch
///         <c>CultureInfo.CurrentCulture</c>: the marking cannot be forgotten, because it happens inside
///         the only accessor. Without it, switching language would leave cached subtrees on screen still
///         rendered in the old one. Same contract as <c>Context.Get</c> and <c>EditContext</c>.
///     </para>
///     <para>
///         <b>Outside a render walk or a handler dispatch, the current culture is undefined for Rask
///         purposes</b> and this falls back to the thread's. That is not an oversight: the session, not
///         the thread, owns the culture, and there is no session to ask from a background timer.
///     </para>
/// </remarks>
public static class RaskCulture
{
    /// <summary>
    ///     Whether any host has configured languages. A pure fast path — when false, the render walk
    ///     never resolves a culture service and every accessor here is a thread-culture read.
    /// </summary>
    /// <remarks>
    ///     The union of the hosts in the process, which is safe precisely because it is not a source of truth: it only
    ///     decides whether to <em>look</em> for one. Two hosts in one process both then pay a lookup, and neither can read
    ///     the other's culture, because the value itself always comes from the session. A host only ever turns it on; a
    ///     test says it for its own flow (<see cref="UseInFlow" />), never for the tests beside it.
    /// </remarks>
    public static bool IsEnabled
    {
        get => FlowEnabled.TryGet(out var flow) ? flow : Volatile.Read(ref _anyHost);
        internal set => Volatile.Write(ref _anyHost, value || Volatile.Read(ref _anyHost));
    }

    private static readonly FlowOverride<bool> FlowEnabled = new();
    private static bool _anyHost;

    /// <summary>
    ///     Makes <see cref="IsEnabled" /> <paramref name="enabled" /> for the calling flow — the test that calls it and
    ///     what it awaits — until the scope is disposed. Test seam: the process's is every other test's too.
    /// </summary>
    internal static IDisposable UseInFlow(bool enabled) => FlowEnabled.Use(enabled);

    /// <summary>
    ///     The language a document is written in when the app configured none: the <c>&lt;html lang&gt;</c>
    ///     every such page carries, and the culture the WASM host formats in so the page never contradicts it.
    /// </summary>
    internal const string UnconfiguredLanguage = AppLanguage.Unconfigured;

    /// <summary>
    ///     The app's own language — the one it names (<c>AddRask(culture: Culture.Hu)</c>, a <c>RaskApp</c>'s <c>c.Cultures</c>,
    ///     WebAssembly's <c>UseCulture</c>), or English when it names none. Text is ordered and compared in it everywhere:
    ///     every text column of the database, a bare <c>OrderBy(x =&gt; x.Name)</c> in memory, and the kit's lists.
    /// </summary>
    /// <remarks>
    ///     Everything the app does begins in it: a page before its visitor's culture, a handler, an endpoint, a job. The
    ///     process's default culture is the first started host's, for a thread of your own — so a list already in memory
    ///     orders as the database does with nothing said. It is the app's, not the visitor's: a page in another language
    ///     still orders its database's rows in this one. <see cref="Current" /> is the visitor's.
    /// </remarks>
    /// <remarks>
    ///     The language of the app whose work is in progress (<c>AppLanguage.Of</c>: its host's options, else a test
    ///     database's, else the started host's), so two hosts in one process each order text in their own.
    /// </remarks>
    public static CultureInfo App => Of(AppLanguage.Of(Ambient.Services));

    /// <summary>The culture of <paramref name="language" />, the language an app names as its own.</summary>
    internal static CultureInfo Of(string language)
    {
        var started = _app;
        return string.Equals(started.Language, language, StringComparison.Ordinal)
            ? started.Culture
            : Others.GetOrAdd(language, static tag => Resolved(tag));
    }

    // The started host's culture, and every other app's language asked about, resolved once each.
    private static StartedApp _app = new(AppLanguage.Unconfigured, Resolved(AppLanguage.Unconfigured));
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, CultureInfo> Others =
        new(StringComparer.Ordinal);

    // The last language→region answer: a memo of a pure function, not state.
    private static HomeOf? _home;

    /// <summary>
    ///     The app's home region: the country of the first language it names — <c>"Rask": { "Cultures": [ "hu", "en" ] }</c>
    ///     is <see cref="Country.HU" /> — and what the app's DATA defaults come from: its time zone (<c>Clock.Zone</c>, when
    ///     <c>Rask:TimeZone</c> names none), and the region a phone or tax number is read in when none is given.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A tag that names its country is that country (<c>hu-HU</c>, <c>en-GB</c>); a bare language is the one
    ///         Unicode CLDR's likely subtags write it in — <c>hu</c> → HU, <c>de</c> → DE, <c>en</c> → US, <c>pt</c> → BR —
    ///         and an app that names no language is English's, US. The first of <c>Rask:Cultures</c> unless its
    ///         <c>DefaultCulture</c> (or the first language named in code, <c>AddRask(culture: …)</c>) says another: the
    ///         app's own language, <see cref="App" />.
    ///     </para>
    ///     <para>
    ///         It is the app's, never the visitor's: inside a request rendered in English it is still HU. What a visitor
    ///         reads — text, formats, <c>&lt;html lang&gt;</c> — follows <see cref="Current" />; what the app keeps does not.
    ///         The same on the server, in the browser and in a test, which reads the app's <c>Rask:Cultures</c> as it starts.
    ///     </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     The app's first language names no country and CLDR knows none it is most likely written in — which an app
    ///     naming it is told as it starts.
    /// </exception>
    public static Country HomeRegion
    {
        get
        {
            var language = AppLanguage.Of(Ambient.Services);
            if (_home is { } home && string.Equals(home.Language, language, StringComparison.Ordinal))
            {
                return home.Region;
            }

            var region = HomeRegions.RegionOf(language);
            _home = new HomeOf(language, region);
            return region;
        }
    }

    /// <summary>
    ///     The culture to format with, and a declaration that the calling component depends on it.
    /// </summary>
    public static CultureInfo Current
    {
        get
        {
            // The walk's culture is its session's, whatever the flag says: another host turns the flag on, and a walk can
            // run where no flow reaches (a continuation the lifecycle runs with the flow suppressed). Only a session
            // whose visitor can choose a language has one to depend on.
            var ctx = LiveRenderContext.CurrentSync;
            if (ctx is not null)
            {
                if (ctx.HasCulture || IsEnabled)
                {
                    ctx.MarkCurrentReadsAmbientState();
                }

                return ctx.Culture;
            }

            if (!IsEnabled)
            {
                return CultureInfo.CurrentCulture;
            }

            if (RaskCultureScope.Current is { } scope)
            {
                return scope.Culture;
            }

            // An async continuation inside a render: the ThreadStatic mirror is gone but the
            // AsyncLocal context is not. No marking here — the walk that could act on it has ended.
            return LiveRenderContext.Current?.Culture ?? CultureInfo.CurrentCulture;
        }
    }

    /// <summary>The language to render text in, and a declaration that the caller depends on it.</summary>
    public static CultureInfo CurrentUI
    {
        get
        {
            // The walk's culture is its session's, whatever the flag says: another host turns the flag on, and a walk can
            // run where no flow reaches (a continuation the lifecycle runs with the flow suppressed). Only a session
            // whose visitor can choose a language has one to depend on.
            var ctx = LiveRenderContext.CurrentSync;
            if (ctx is not null)
            {
                if (ctx.HasCulture || IsEnabled)
                {
                    ctx.MarkCurrentReadsAmbientState();
                }

                return ctx.UICulture;
            }

            if (!IsEnabled)
            {
                return CultureInfo.CurrentUICulture;
            }

            if (RaskCultureScope.Current is { } scope)
            {
                return scope.UICulture;
            }

            return LiveRenderContext.Current?.UICulture ?? CultureInfo.CurrentUICulture;
        }
    }

    /// <summary>Whether the current culture is written right-to-left.</summary>
    public static bool IsRightToLeft => Current.TextInfo.IsRightToLeft;

    /// <summary>
    ///     The value for <c>&lt;html lang&gt;</c>, or <c>null</c> when culture support is off so the
    ///     document keeps its existing default.
    /// </summary>
    /// <remarks>
    ///     Returning <c>null</c> rather than the negotiated name when nothing is configured is what keeps
    ///     every existing app's HTML byte-for-byte identical: otherwise <c>lang="en"</c> would silently
    ///     become <c>lang="en-US"</c> on any US-locale machine and churn every golden file and E2E
    ///     assertion in the repo.
    /// </remarks>
    public static string? HtmlLang
    {
        get
        {
            // Deliberately NOT gated on IsEnabled alone. That flag says some host in this process
            // configured cultures, which is not a fact about the render in front of you: a static
            // ToHtml or a unit test has no session, and reporting the machine's locale there would
            // turn lang="en" into lang="en-US" on a US machine — changing the HTML of apps that never
            // asked for localization, and making the answer depend on what else the process is doing.
            if (LiveRenderContext.CurrentSync is not { HasCulture: true } ctx)
            {
                return null;
            }

            var name = ctx.UICulture.Name;
            return name.Length == 0 ? null : name;
        }
    }

    /// <summary>
    ///     <see cref="Dir.Rtl" /> for a right-to-left culture, otherwise <c>null</c> so no <c>dir</c> attribute
    ///     is emitted at all — left-to-right is the HTML default, and emitting it would change every
    ///     existing page.
    /// </summary>
    public static Dir? HtmlDir =>
        LiveRenderContext.CurrentSync is { HasCulture: true } ctx && ctx.Culture.TextInfo.IsRightToLeft
            ? Dir.Rtl
            : null;

    /// <summary>
    ///     Makes the language <paramref name="options" /> name the app's (<see cref="App" />): its default, else its first
    ///     language, else English.
    /// </summary>
    /// <returns>The app's culture.</returns>
    internal static CultureInfo UseApp(RaskCultureOptions? options) =>
        UseAppLanguage(((IAppLanguageSource?)options)?.AppLanguage ?? AppLanguage.Unconfigured);

    /// <summary>Makes <paramref name="language" /> the app's (<see cref="App" />).</summary>
    /// <param name="language">A BCP&#160;47 tag.</param>
    /// <returns>The app's culture.</returns>
    internal static CultureInfo UseAppLanguage(string language)
    {
        var started = new StartedApp(language, Resolved(language));
        _app = started;
        Rask.AppLanguage.Started = language;
        return started.Culture;
    }

    /// <summary>
    ///     Makes the language <paramref name="options" /> name the process's (<see cref="UseApp" />,
    ///     <see cref="UseAppAsProcessDefault" />) as a host starts — where none has yet: the process's language is one
    ///     value, and a host that starts beside another must not turn what the first left to it. Everything a host does
    ///     reads the host's own instead (<see cref="HostCulture" />); work started outside every host's scope — a timer, a
    ///     thread or a hosted service of the app's own — reads the process's. With one host a process, as an app runs, that
    ///     is the app's own language.
    /// </summary>
    internal static void StartApp(RaskCultureOptions? options)
    {
        lock (Others)
        {
            if (Rask.AppLanguage.Started is null)
            {
                _ = UseApp(options);
                UseAppAsProcessDefault();
            }
        }
    }

    /// <summary>
    ///     Makes the app's culture (<see cref="App" />) the process's default — values written in its country's culture,
    ///     text in its language — so a bare <c>OrderBy</c> over a list in memory, on any thread that set no culture of its
    ///     own, orders as the database does.
    /// </summary>
    internal static void UseAppAsProcessDefault()
    {
        var app = _app.Culture;
        CultureInfo.DefaultThreadCurrentCulture = FormattingCulture.Of(app);
        CultureInfo.DefaultThreadCurrentUICulture = app;
    }

    // A runtime with no culture data (an English-only browser app) still answers: English as the invariant culture.
    private static CultureInfo Resolved(string language)
    {
        _ = RaskCultureResolver.TryResolve(language, out var culture);
        return culture;
    }

    private sealed record HomeOf(string Language, Country Region);

    private sealed record StartedApp(string Language, CultureInfo Culture);
}
