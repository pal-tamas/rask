using System.Reflection;
using System.Text.Json;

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
///         test project that references the app gets copied from it.
///     </para>
///     <para>
///         Only what nothing said yet: a host already started (<c>Page.Visit</c>) said it itself, and a test's own scope
///         (<c>Test.StoredTimes</c>) wins over both.
///     </para>
/// </remarks>
internal static class AppClockAdoption
{
    /// <summary>The environment a test boots its app in (<c>Page.Visit</c>), whose appsettings file is read over the base one.</summary>
    private const string TestEnvironment = "Test";

    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private static readonly Lazy<bool> Adopted = new(AdoptOnce, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Makes the app's clock the process's, once, where nothing has said one yet.</summary>
    /// <exception cref="ArgumentException">The app keeps the wall clock and names no zone, or names one this machine does not know.</exception>
    /// <exception cref="InvalidOperationException"><c>Rask:StoredTimes</c> is neither <c>Local</c> nor <c>Utc</c>.</exception>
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
        var zone = Coded(code, StoredTimesSetting.TimeZoneKey) ?? Configured(directory, environment, StoredTimesSetting.TimeZoneKey);
        var stored = Coded(code, StoredTimesSetting.StoredTimesKey) ?? Configured(directory, environment, StoredTimesSetting.StoredTimesKey);
        return new AppClockSettings(zone, StoredTimesSetting.Parse(stored));
    }

    /// <summary>Makes <paramref name="clock" /> the process's where nothing has said one yet.</summary>
    /// <param name="clock">What the app says of its clock.</param>
    internal static void Apply(AppClockSettings clock)
    {
        if (clock.TimeZone is { } zone && AmbientClock.ConfiguredZone is null)
        {
            AmbientClock.Configure(zone, $"The app's zone, \"{zone}\", which its tests adopt,");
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

    private static string? Coded(List<AssemblyMetadataAttribute> metadata, string key) =>
        metadata.LastOrDefault(m => string.Equals(m.Key, key, StringComparison.Ordinal))?.Value is { Length: > 0 } value ? value : null;

    // As WebApplication layers them: the environment over appsettings.Test.json over appsettings.json.
    private static string? Configured(string directory, Func<string, string?> environment, string key)
    {
        if (environment(key.Replace(":", "__", StringComparison.Ordinal)) is { Length: > 0 } fromEnvironment)
        {
            return fromEnvironment;
        }

        return FromFile(Path.Combine(directory, $"appsettings.{TestEnvironment}.json"), key)
               ?? FromFile(Path.Combine(directory, "appsettings.json"), key);
    }

    private static string? FromFile(string path, string key)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using var settings = JsonDocument.Parse(File.ReadAllText(path), Lenient);
        var node = settings.RootElement;
        foreach (var part in key.Split(':'))
        {
            if (Child(node, part) is not { } child)
            {
                return null;
            }

            node = child;
        }

        return node.ValueKind == JsonValueKind.String ? node.GetString() : null;
    }

    // Configuration keys are matched without regard to case, as IConfiguration matches them.
    private static JsonElement? Child(JsonElement node, string name)
    {
        if (node.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var property in node.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }
}
