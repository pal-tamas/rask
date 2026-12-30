using System.Globalization;

namespace Rask.Core.Globalization;

/// <summary>
///     The culture a piece of a host's work is done in, read off that host's own services: its visitor's where the app
///     names languages, else the app's one language.
/// </summary>
/// <remarks>
///     Never the thread's: what a thread with no culture of its own reads is the process's default, which every host that
///     starts in the process sets to its own language. A page of one host would turn into the language of the next.
/// </remarks>
/// <param name="Visitor">The visitor's culture, or null where the app names no languages to choose from.</param>
/// <param name="App">The app's own language.</param>
internal readonly record struct HostCulture(IRaskCulture? Visitor, CultureInfo App)
{
    /// <summary>The culture values are written in, before <see cref="FormattingCulture" /> reads its country's.</summary>
    internal CultureInfo Culture => Visitor?.Culture ?? App;

    /// <summary>The language text is written in.</summary>
    internal CultureInfo UICulture => Visitor?.UICulture ?? App;

    /// <summary>The culture of the host <paramref name="services" /> are of, or null where they are no host's.</summary>
    internal static HostCulture? Of(IServiceProvider? services)
    {
        if (services is null)
        {
            return null;
        }

        var source = services.GetService(typeof(IAppLanguageSource)) as IAppLanguageSource;

        // Only an app with languages has a visitor's culture to resolve; one that names none pays for no service.
        var visitor = source is RaskCultureOptions { SupportedCultures.Count: 0 }
            ? null
            : services.GetService(typeof(IRaskCulture)) as IRaskCulture;
        if (visitor is { Supported.Count: > 0 })
        {
            return new HostCulture(visitor, visitor.UICulture);
        }

        return source is null ? null : new HostCulture(null, RaskCulture.Of(source.AppLanguage));
    }
}
