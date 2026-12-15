namespace Rask.Server.Tests.App;

/// <summary>
///     The tests of the app's zone, which is the process's: each starts with no zone named — the UTC every other test of
///     this assembly runs on (<see cref="UtcAppZone" />) put aside — and puts it back. Serialised, so no page rendered
///     beside them reads a zone one of them is trying.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AppZoneCollection
{
    public const string Name = "AppZone";
}

/// <summary>What an <see cref="AppZoneCollection" /> test starts from and gives back: the app's zone, its home zone and how moments are kept.</summary>
public abstract class AppZoneScope : IDisposable
{
    private readonly TimeZoneInfo? _configured = AmbientClock.ConfiguredZone;
    private readonly TimeZoneInfo? _home = AmbientClock.HomeZone;
    private readonly StoredTimes _stored = AmbientClock.ConfiguredStoredTimes;

    protected AppZoneScope()
    {
        AmbientClock.ConfiguredZone = null;
        AmbientClock.HomeZone = null;
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            AmbientClock.ConfiguredZone = _configured;
            AmbientClock.HomeZone = _home;
            AmbientClock.ConfiguredStoredTimes = _stored;
        }
    }
}
