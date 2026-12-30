using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rask.Benchmarks.Infrastructure;
using Rask.Core.Globalization;
using Rask.Server;
using Rask.Values;

namespace Rask.Benchmarks;

/// <summary>
///     What a live update of the 20-row page allocates in an app that was started, one an app a process, as an app runs: with no
///     language named, and with two, for a visitor who reads the app's own and for one who reads the other.
/// </summary>
/// <remarks>
///     The language is what differs between a container and a started host: a page writes in its own, and writing it into the
///     flow costs where the process is in another. A run of its own for each app (<c>allocation-profile --check host</c>, <c>languages</c>),
///     for the process's language is the first started host's.
/// </remarks>
internal static class StartedHostUpdates
{
    /// <summary>The update of an app that names no language.</summary>
    internal static int CheckWithNoLanguage() => Check(languages: false, ("StartedHostUpdate20Rows", null));

    /// <summary>The updates of an app in Hungarian that ships English too.</summary>
    internal static int CheckWithLanguages() =>
        Check(languages: true, ("OwnLanguageUpdate20Rows", null), ("OtherLanguageUpdate20Rows", "en"));

    private static int Check(bool languages, params (string Row, string? Visitor)[] rows)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        _ = languages
            ? builder.AddRask(culture: Culture.Hu, configureCulture: static o => o.SupportedCultures.Add(Culture.En))
            : builder.AddRask();
        var app = builder.Build();
        app.UseWebSockets();
        app.MapRask<BigTableApp>();
        app.StartAsync().GetAwaiter().GetResult();

        var red = 0;
        foreach (var (row, visitor) in rows)
        {
            red |= AllocationProfileReport.CheckUpdate(row, app.Services, session => Read(session, visitor));
        }

        app.StopAsync().GetAwaiter().GetResult();
        app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        return red;
    }

    // The visitor's language as their request seeds it.
    private static void Read(LiveSession session, string? visitor)
    {
        if (visitor is not null)
        {
            var options = session.Services.GetRequiredService<RaskCultureOptions>();
            if (!RaskCultureNegotiator.TrySelect(visitor, options, out var chosen))
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The app does not ship '{visitor}'."));
            }

            session.Services.GetRequiredService<SessionCulture>().Seed(chosen);
        }
    }
}
