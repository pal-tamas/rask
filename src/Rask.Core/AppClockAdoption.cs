using System.Reflection;
using Rask.Core.Globalization;

namespace Rask.Core;

/// <summary>
///     The app's clock, for its tests: the zone it names and how its database keeps moments, read as the app reads them
///     as it starts — so a <c>TestDatabase</c> keeps a moment as the app's database does, and a page a test renders shows
///     the app's wall clock, with no host started.
/// </summary>
/// <remarks>
///     <para>
///         The code's choice first — <c>AddRask(timeZone: …, storedTimes: …)</c> or a RaskApp's <c>c.TimeZone</c> and
///         <c>c.StoredTimes</c>, written into the app's assembly as <c>AssemblyMetadata</c> by the generator that also writes
///         its design-time factory — then <c>Rask:TimeZone</c> and <c>Rask:StoredTimes</c> in the environment
///         (<c>Rask__StoredTimes</c>), <c>appsettings.Test.json</c> and <c>appsettings.json</c> beside the tests, which a
///         test project that references the app gets copied from it. With no zone named, the one zone of the app's home
///         region (its first language, <see cref="AppLanguageAdoption" />), as the app starts with it.
///     </para>
///     <para>
///         Only what nothing said yet: a host already started (<c>Rendered.Visit</c>) said it itself, and a test's own scope
///         (<c>Test.StoredTimes</c>) wins over both.
///     </para>
/// </remarks>
internal static class AppClockAdoption
{
    private static readonly Lazy<bool> Adopted = new(AdoptOnce, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Makes the app's clock the process's, once, where nothing has said one yet.</summary>
    /// <exception cref="ArgumentException">The app keeps the wall clock and names no zone, or names one this machine does not know.</exception>
    /// <exception cref="InvalidOperationException">
    ///     <c>Rask:StoredTimes</c> is neither <c>Local</c> nor <c>Utc</c>; or the app names no zone and its home region keeps
    ///     several.
    /// </exception>
    internal static void Adopt() => _ = Adopted.Value;

    /// <summary>What the app says of its clock: its code's <paramref name="metadata" />, else its configuration.</summary>
    /// <param name="metadata">The app assembly's <c>AssemblyMetadata</c>.</param>
    /// <param name="directory">Where the tests run from, beside the appsettings files.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <exception cref="InvalidOperationException"><c>Rask:StoredTimes</c> is neither <c>Local</c> nor <c>Utc</c>.</exception>
    internal static AppClockSettings Read(
        IEnumerable<AssemblyMetadataAttribute> metadata, string directory, Func<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(environment);

        var code = metadata.ToList();
        var zone = AppSettingsBesideTests.Coded(code, StoredTimesSetting.TimeZoneKey)
                   ?? AppSettingsBesideTests.Read(directory, environment, StoredTimesSetting.TimeZoneKey);
        var stored = AppSettingsBesideTests.Coded(code, StoredTimesSetting.StoredTimesKey)
                     ?? AppSettingsBesideTests.Read(directory, environment, StoredTimesSetting.StoredTimesKey);
        return new AppClockSettings(zone, StoredTimesSetting.Parse(stored), AppLanguageAdoption.Read(code, directory, environment));
    }

    /// <summary>Makes <paramref name="clock" /> the process's where nothing has said one yet.</summary>
    /// <param name="clock">What the app says of its clock.</param>
    /// <exception cref="InvalidOperationException">
    ///     The app names no zone and its home region keeps several (or none), or its first language names no country.
    /// </exception>
    internal static void Apply(AppClockSettings clock)
    {
        if (clock.TimeZone is { } zone && AmbientClock.ConfiguredZone is null)
        {
            AmbientClock.Configure(zone, $"The app's zone, \"{zone}\", which its tests adopt,");
        }
        else if (clock.TimeZone is null && clock.Language is { } language && AmbientClock.AppZone is null)
        {
            // The zone the app's home region keeps, as the app starts with it: hu → Europe/Budapest.
            HomeRegions.UseZoneOf(language);
        }

        if (clock.StoredTimes is { } stored && !AmbientClock.StoredTimesConfigured)
        {
            AmbientClock.Configure(stored, $"The app's StoredTimes.{stored}, which its tests adopt,");
        }
    }

    private static bool AdoptOnce()
    {
        var metadata = AppUnderTest.Assembly?.GetCustomAttributes<AssemblyMetadataAttribute>() ?? [];
        Apply(Read(metadata, AppContext.BaseDirectory, Environment.GetEnvironmentVariable));
        return true;
    }
}
