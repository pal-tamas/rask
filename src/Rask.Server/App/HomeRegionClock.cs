using Rask.Core.Globalization;

namespace Rask;

/// <summary>
///     The app's clock as its languages leave it: the first language's home region is checked, and where the app named no
///     zone, that region's one zone becomes the wall clock's — then how moments are stored, which may need that zone.
/// </summary>
internal sealed class HomeRegionClock(bool zoneNamed, StoredTimes? storedTimes, string? storedTimesCall)
{
    internal void Apply(RaskCultureOptions options)
    {
        var language = options.SupportedCultures.Count > 0 || options.DefaultCulture is { Length: > 0 }
            ? ((IAppLanguageSource)options).AppLanguage
            : null;

        // Known as the host starts, whether or not the zone comes from it: a tag CLDR knows no country of fails here.
        if (language is not null)
        {
            _ = HomeRegions.RegionOf(language);
        }

        if (!zoneNamed)
        {
            HomeRegions.UseZoneOf(language);
        }

        if (storedTimes is { } stored)
        {
            AmbientClock.Configure(stored, storedTimesCall!);
        }
    }
}
