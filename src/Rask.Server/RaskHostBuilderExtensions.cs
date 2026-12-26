using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Core;
using Rask.Core.Globalization;
using Rask.Core.Live;

namespace Rask.Server;

/// <summary>Wires Rask into a host builder: <c>builder.AddRask()</c>.</summary>
public static class RaskHostBuilderExtensions
{
    /// <summary>
    ///     Registers the Rask server-side live-rendering services, as <c>builder.Services.AddRask(…)</c> does, and
    ///     registers the app's own classes its pages and components ask for when the host is BUILT — after everything
    ///     <c>Program.cs</c> registered, by <c>TryAdd</c> — so a class the app registers itself, before this call or after
    ///     it, is registered once, as the app said.
    /// </summary>
    /// <remarks>
    ///     <code>
    ///     var builder = WebApplication.CreateBuilder(args);
    ///     builder.AddRask(culture: Culture.Hu, timeZone: "Europe/Budapest");
    ///     builder.Services.AddSingleton&lt;OpsStats&gt;();   // the one OpsStats, wherever this line stands
    ///     </code>
    ///     The registration at build time goes through the builder's container factory: a host that installs a
    ///     container of its own (<c>ConfigureContainer</c>) after this call replaces it.
    /// </remarks>
    /// <typeparam name="TBuilder">The host builder: a <c>WebApplicationBuilder</c>, or any other <see cref="IHostApplicationBuilder" />.</typeparam>
    /// <param name="builder">The host builder.</param>
    /// <param name="configure">Per-app live-runtime options, as <c>services.AddRask</c> takes them.</param>
    /// <param name="configureServer">Server-host limits, as <c>services.AddRask</c> takes them.</param>
    /// <param name="configureCulture">The languages the app ships, as <c>services.AddRask</c> takes them.</param>
    /// <param name="culture">The language the app is written in, as <c>services.AddRask</c> takes it.</param>
    /// <param name="timeZone">The zone of the app's wall clock, as <c>services.AddRask</c> takes it.</param>
    /// <param name="storedTimes">How the database keeps moments, as <c>services.AddRask</c> takes it.</param>
    /// <returns>The same <paramref name="builder" />, for chaining.</returns>
    public static TBuilder AddRask<TBuilder>(this TBuilder builder,
        Action<RaskLiveOptions>? configure = null,
        Action<RaskServerOptions>? configureServer = null,
        Action<RaskCultureOptions>? configureCulture = null,
        Values.Culture? culture = null,
        string? timeZone = null,
        StoredTimes? storedTimes = null)
        where TBuilder : IHostApplicationBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        RaskEndpointExtensions.AddRaskServices(builder.Services, appServicesNow: false, configure, configureServer,
            configureCulture, culture, timeZone, storedTimes);
        AddAppServicesAtBuild(builder);
        return builder;
    }

    // The container the host would have made — validated in Development, as the host's default factory does — with the
    // app's own classes added last, when Build() makes it.
    internal static void AddAppServicesAtBuild(IHostApplicationBuilder builder)
    {
        var development = builder.Environment.IsDevelopment();
        builder.ConfigureContainer(
            new DefaultServiceProviderFactory(new ServiceProviderOptions { ValidateScopes = development, ValidateOnBuild = development }),
            static services => AppServiceRegistry.AddTo(services));
    }
}
