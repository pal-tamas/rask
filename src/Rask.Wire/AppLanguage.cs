namespace Rask;

/// <summary>
///     The app's own language — the one it names, or English — which its text is ordered and compared in: every text
///     column of its database, and a bare <c>OrderBy</c> in memory.
/// </summary>
/// <remarks>
///     <para>
///         Here, beside the app's zone (<see cref="AmbientClock" />), because every data package reads it and not all of
///         them see the culture options: <c>Rask.SqlServer</c> references nothing of Rask's but this.
///     </para>
///     <para>
///         A provider's <c>UseRaskX(services)</c> asks <see cref="Of" /> as a context's options are built — which can be
///         before the host has started, in a migration run ahead of <c>app.Run()</c> — so the options the host will start
///         with (<see cref="IAppLanguageSource" />) win; then a test's database started with culture options of its own
///         (<see cref="UseInFlow" />), then <see cref="Started" />, which only a started host has set.
///     </para>
/// </remarks>
internal static class AppLanguage
{
    /// <summary>The language of an app that names none.</summary>
    internal const string Unconfigured = "en";

    private static readonly AsyncLocal<string?> Flow = new();

    /// <summary>The language of the first host started in the process, as a BCP&#160;47 tag; null before one.</summary>
    internal static string? Started { get; set; }

    /// <summary>
    ///     The language the app named — its host's, else a test's database's, else the started host's — or null where
    ///     nothing named one: what a sentence made of the model's names is read in (<c>RaskStrings.InAppLanguage</c>).
    /// </summary>
    /// <param name="services">The services of the work in progress, or null outside any.</param>
    internal static string? Named(IServiceProvider? services) =>
        (services?.GetService(typeof(IAppLanguageSource)) as IAppLanguageSource)?.AppLanguage ?? Flow.Value ?? Started;

    /// <summary>The app's language, as a BCP&#160;47 tag.</summary>
    /// <param name="services">The app's services, or null where a context is configured without them.</param>
    internal static string Of(IServiceProvider? services) =>
        Named(services) ?? Unconfigured;

    /// <summary>
    ///     Makes the language <paramref name="services" /> name the app's for the rest of this async flow, when they name
    ///     one: a test's database, started with the culture options its app has, and no host.
    /// </summary>
    internal static void UseInFlow(IServiceProvider services)
    {
        if (services.GetService(typeof(IAppLanguageSource)) is IAppLanguageSource source)
        {
            Flow.Value = source.AppLanguage;
        }
    }
}
