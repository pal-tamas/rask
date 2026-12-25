using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Rask;

/// <summary>Registers Rask's events into an <see cref="IServiceCollection"/>.</summary>
public static class RaskEventsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the <see cref="IEvents"/> and every source-generated event handler discovered in the
    /// loaded assemblies. Call once at startup. Host-agnostic — the same call works on the Rask Server and WASM hosts.
    /// </summary>
    /// <remarks>
    /// <see cref="EventOptions"/> reads the <c>Rask:Events</c> configuration section first and then
    /// <paramref name="configure"/>, so code wins. Unlike every other Rask section it is read <b>here, while
    /// registering</b>, like the handlers it adds, which cannot change once the container is built. It comes from the host builder's configuration as it stands at this call —
    /// appsettings, environment variables and user secrets are all loaded by then — and a container that is not a
    /// host (a test, a browser app) reads none.
    /// </remarks>
    public static IServiceCollection AddRaskEvents(this IServiceCollection services, Action<EventOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Idempotent: a second call (e.g. a shared library and the app host both register) is a no-op,
        // so handlers aren't double-registered and the first call's options win consistently. The
        // execution snapshot is registered by this method alone, so it doubles as the marker.
        if (services.Any(static d => d.ServiceType == typeof(EventExecutionOptions)))
        {
            return services;
        }

        var options = new EventOptions();
        ApplyConfiguration(options, HostConfiguration(services));
        configure?.Invoke(options);
        options.Validate();

        // The dispatcher is transient so it captures whatever provider resolves it (the per-session
        // scope on Server, the root scope on WASM); it holds no per-session state.
        services.TryAddTransient<LocalEvents>();
        services.TryAddTransient<IEvents>(static sp => sp.GetRequiredService<LocalEvents>());
        // Who hears which event in this container's work: the process's table, unless the flow building it has one of its
        // own (a test's).
        services.TryAddSingleton(EventTable.ForHost());

        AddEvents(services, options);

        // Apply the generated handler registrations (populated by [ModuleInitializer]s at module load). A handler is
        // cheap and stateless, so each is transient.
        EventRegistry.ApplyRegistrations(services, ServiceLifetime.Transient);

        return services;
    }

    private static void AddEvents(IServiceCollection services, EventOptions options)
    {
        var execution = new EventExecutionOptions
        {
            PublishStrategy = options.EventPublishStrategy,
            StopOnFirstException = options.StopOnFirstEventException,
        };

        services.TryAddSingleton(execution);

        // Events has no provider of its own outside work in progress. Two hooks, because neither covers
        // everything: the hosted service runs before anything is dispatched but only in a host, and EventsRoot
        // covers every container — a browser app, a test — but only once something resolves a dispatcher.
        services.TryAddSingleton<EventsRoot>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, EventsStart>());
    }

    /// <summary>Reads the <c>Rask:Events</c> section onto <paramref name="options"/>, key by key.</summary>
    /// <remarks>
    /// Parsed by hand rather than bound: this package runs in the browser too, and two scalars do not warrant putting
    /// the configuration binder into every WASM bundle that publishes an event.
    /// </remarks>
    internal static void ApplyConfiguration(EventOptions options, IConfiguration? configuration)
    {
        if (configuration is null)
        {
            return;
        }

        Retired(configuration.GetSection("Rask:Cqrs"));
        var section = configuration.GetSection("Rask:Events");

        if (section[nameof(EventOptions.EventPublishStrategy)] is { Length: > 0 } strategy)
        {
            options.EventPublishStrategy =
                ParseName<EventPublishStrategy>(strategy, nameof(EventOptions.EventPublishStrategy));
        }

        if (section[nameof(EventOptions.StopOnFirstEventException)] is { Length: > 0 } stop)
        {
            options.StopOnFirstEventException = ParseBool(stop, nameof(EventOptions.StopOnFirstEventException));
        }
    }

    // Rask.Cqrs' section, retired with the package: left in place it would read as if it still decided something. Its
    // event keys are read from Rask:Events now; the request keys (HandlerLifetime, ValidateRequests) decide nothing.
    private static void Retired(IConfigurationSection section)
    {
        if (section.GetChildren().FirstOrDefault() is { } key)
        {
            throw new InvalidOperationException(
                $"Rask:Cqrs:{key.Key} is retired with Rask.Cqrs: move an event setting (EventPublishStrategy, "
                + "StopOnFirstEventException) to Rask:Events, and delete the rest from the configuration.");
        }
    }

    // The host's configuration as it stands at this call. HostApplicationBuilder (and so WebApplicationBuilder) and the
    // generic HostBuilder register their HostBuilderContext as an INSTANCE, and it carries the app's configuration.
    // IConfiguration itself is registered through a factory, so it cannot be read before the container exists. Keyed
    // descriptors are skipped before ImplementationInstance is read, because that property throws on one.
    private static IConfiguration? HostConfiguration(IServiceCollection services)
    {
        foreach (var descriptor in services)
        {
            if (descriptor.ServiceType == typeof(HostBuilderContext)
                && !descriptor.IsKeyedService
                && descriptor.ImplementationInstance is HostBuilderContext context)
            {
                return context.Configuration;
            }
        }

        return null;
    }

    // Names only: Enum.TryParse on its own would also accept "7", which names nothing anyone would write on purpose.
    private static TEnum ParseName<TEnum>(string value, string key)
        where TEnum : struct, Enum =>
        !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
        && Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed)
        && Enum.IsDefined(parsed)
            ? parsed
            : throw new InvalidOperationException(
                $"Rask:Events:{key} is '{value}'; use one of: {string.Join(", ", Enum.GetNames<TEnum>())}.");

    private static bool ParseBool(string value, string key) =>
        bool.TryParse(value, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Rask:Events:{key} is '{value}'; use true or false.");
}
