using System.Globalization;

namespace Rask.Core.Globalization;

/// <summary>
///     Carries the session's culture across a handler dispatch, where there is no render context to read
///     it from.
/// </summary>
/// <remarks>
///     Same shape as <c>DispatchServicesScope</c>, and pushed beside it. <see cref="AsyncLocal{T}" />
///     rather than <c>[ThreadStatic]</c> because a handler may await and resume on another thread.
///     <para>
///         This is the <em>second</em> of the two seams, not the primary one. The render walk does not
///         rely on it: <c>LiveRenderContext</c> re-reads the culture from the session on every walk,
///         which is what makes culture survive <c>LifecycleSyncContext</c>'s deliberate
///         <c>ExecutionContext.SuppressFlow()</c> — an <c>AsyncLocal</c> cannot cross that, and neither
///         can <c>CultureInfo.CurrentCulture</c>, which is itself an <c>AsyncLocal</c>.
///     </para>
/// </remarks>
internal static class RaskCultureScope
{
    private static readonly AsyncLocal<Entry?> _current = new();

    public static Entry? Current => _current.Value;

    public static IDisposable Push(CultureInfo culture, CultureInfo uiCulture)
    {
        var previous = _current.Value;
        _current.Value = new Entry(culture, uiCulture);
        return new Popper(previous);
    }

    /// <summary>
    ///     Pushes the culture of the host <paramref name="services" /> are of (<see cref="HostCulture" />): its visitor's,
    ///     else the app's one language.
    /// </summary>
    /// <remarks>
    ///     Also pins the thread's culture for the handler's duration, for the same reason the render walk does — code the
    ///     handler calls may format through the ambient culture. An app that names no languages, alone in its process, is in
    ///     its own language already: nothing is pushed, allocated or written on its dispatch path then.
    /// </remarks>
    public static IDisposable PushFrom(IServiceProvider? services)
    {
        if (HostCulture.Of(services) is not { } host)
        {
            return NullScope.Instance;
        }

        // Values are written in the language's country's culture, as the render walk writes them (#1305).
        var formatting = FormattingCulture.Of(host.Culture);
        return host.Visitor is null && IsAmbient(formatting, host.App)
            ? NullScope.Instance
            : new PinnedScope(Push(formatting, host.UICulture), formatting, host.UICulture);
    }

    // Whether the flow is in these cultures already, by Rask's own scope where there is one.
    private static bool IsAmbient(CultureInfo culture, CultureInfo uiCulture) =>
        ReferenceEquals(CultureInfo.CurrentCulture, culture)
        && ReferenceEquals(CultureInfo.CurrentUICulture, uiCulture)
        && (Current is not { } scope || (ReferenceEquals(scope.Culture, culture) && ReferenceEquals(scope.UICulture, uiCulture)));

    /// <summary>
    ///     Pushes the app's own culture (<see cref="RaskCulture.App" />) for background work — a job, an outbox handler, a
    ///     mail — which has no visitor and so no request culture: what it formats, orders and writes is in the app's
    ///     language, whatever flow enqueued it. Nothing where no host and no test has named the app's language yet.
    /// </summary>
    public static IDisposable PushApp() =>
        AppLanguage.Named(Ambient.Services) is null ? NullScope.Instance : PushAppCulture(RaskCulture.App);

    /// <summary>Pushes <paramref name="app" /> as <see cref="PushApp" /> pushes the app's culture, and pins the thread's.</summary>
    /// <param name="app">The app's culture: its values written in its country's culture, its text in its language.</param>
    public static IDisposable PushAppCulture(CultureInfo app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var formatting = FormattingCulture.Of(app);
        return new PinnedScope(Push(formatting, app), formatting, app);
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();

        public void Dispose()
        {
        }
    }

    // Pops the AsyncLocal entry and unpins the thread culture, in that order.
    private sealed class PinnedScope : IDisposable
    {
        private readonly IDisposable _inner;
        private readonly CultureInfo _culture;
        private readonly CultureInfo _previousCulture;
        private readonly CultureInfo _previousUICulture;
        private readonly CultureInfo _uiCulture;

        public PinnedScope(IDisposable inner, CultureInfo culture, CultureInfo uiCulture)
        {
            _inner = inner;
            _culture = culture;
            _uiCulture = uiCulture;
            _previousCulture = CultureInfo.CurrentCulture;
            _previousUICulture = CultureInfo.CurrentUICulture;
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }

        public void Dispose()
        {
            // Only unpin what is still ours: an awaited handler can resume on a different thread, and
            // restoring there would stamp a foreign value onto a thread this scope never touched.
            if (ReferenceEquals(CultureInfo.CurrentCulture, _culture))
            {
                CultureInfo.CurrentCulture = _previousCulture;
            }

            if (ReferenceEquals(CultureInfo.CurrentUICulture, _uiCulture))
            {
                CultureInfo.CurrentUICulture = _previousUICulture;
            }

            _inner.Dispose();
        }
    }

    internal sealed record Entry(CultureInfo Culture, CultureInfo UICulture);

    private sealed class Popper(Entry? previous) : IDisposable
    {
        public void Dispose() => _current.Value = previous;
    }
}
