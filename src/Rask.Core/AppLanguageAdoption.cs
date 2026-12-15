using System.Globalization;
using System.Reflection;
using Rask.Core.Globalization;

namespace Rask.Core;

/// <summary>
///     The app's language, for its tests: read as the app reads it as it starts — so a bare <c>OrderBy(x =&gt; x.Name)</c>
///     in a test orders as the app does, and a <c>TestDatabase</c> compares text as the app's database does, with no host
///     started.
/// </summary>
/// <remarks>
///     <para>
///         The code's override first — <c>AddRask(culture: …)</c> or a RaskApp's first <c>c.Cultures</c> entry, written into
///         the app's assembly as <c>AssemblyMetadata</c> (<c>Rask:Culture</c>) by the generator that also writes its
///         design-time factory — then <c>Rask:Cultures</c>, where an app names it: the environment (<c>Rask__Cultures__0</c>),
///         <c>appsettings.Test.json</c> and <c>appsettings.json</c> beside the tests, its <c>DefaultCulture</c> else its first
///         entry, as <c>RaskCultureOptions</c> reads them.
///     </para>
///     <para>
///         Only where nothing said one yet: a host already started (<c>Rendered.Visit</c>) said it itself. An app that names
///         no language leaves the process's culture as it is.
///     </para>
/// </remarks>
internal static class AppLanguageAdoption
{
    /// <summary>The <c>AssemblyMetadata</c> key the app's code names its language under.</summary>
    internal const string CodedKey = "Rask:Culture";

    private static readonly Lazy<string?> Adopted = new(AdoptOnce, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Makes the app's language the process's, once, where nothing has said one yet.</summary>
    internal static void Adopt() => _ = Adopted.Value;

    /// <summary>
    ///     <see cref="Adopt" />, and makes the app's culture this flow's — a test's, as it begins — where the app names a
    ///     language: the process's default reaches only a flow that set no culture of its own, and a test framework's
    ///     runner may have set one.
    /// </summary>
    internal static void UseInThisFlow()
    {
        if (Adopted.Value is null)
        {
            return;
        }

        CultureInfo.CurrentCulture = FormattingCulture.Of(RaskCulture.App);
        CultureInfo.CurrentUICulture = RaskCulture.App;
    }

    /// <summary>The language the app names — its code's <paramref name="metadata" />, else its configuration — or null.</summary>
    /// <param name="metadata">The app assembly's <c>AssemblyMetadata</c>.</param>
    /// <param name="directory">Where the tests run from, beside the appsettings files.</param>
    /// <param name="environment">Reads an environment variable.</param>
    internal static string? Read(IEnumerable<AssemblyMetadataAttribute> metadata, string directory, Func<string, string?> environment) =>
        AppSettingsBesideTests.Coded(metadata, CodedKey)
        ?? AppSettingsBesideTests.Read(directory, environment, "Rask:Cultures:DefaultCulture")
        ?? AppSettingsBesideTests.Read(directory, environment, "Rask:Cultures:0")
        ?? AppSettingsBesideTests.Read(directory, environment, "Rask:Cultures:SupportedCultures:0");

    /// <summary>
    ///     Makes <paramref name="language" /> the app's (<see cref="RaskCulture.App" />) and the process's default culture,
    ///     where no host has said one yet.
    /// </summary>
    /// <param name="language">What the app names, or null where it names nothing.</param>
    internal static void Apply(string? language)
    {
        if (language is null || AppLanguage.Started is not null)
        {
            return;
        }

        _ = RaskCulture.UseAppLanguage(language);
        RaskCulture.UseAppAsProcessDefault();
    }

    // The language the app names, or null where it names none.
    private static string? AdoptOnce()
    {
        var metadata = AppUnderTest.Assembly?.GetCustomAttributes<AssemblyMetadataAttribute>() ?? [];
        var language = Read(metadata, AppContext.BaseDirectory, Environment.GetEnvironmentVariable);
        Apply(language);
        return language;
    }
}
