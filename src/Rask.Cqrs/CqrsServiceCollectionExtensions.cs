using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Rask.Cqrs;

/// <summary>Registers Rask.Cqrs into an <see cref="IServiceCollection"/>.</summary>
public static class CqrsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the <see cref="IDispatcher"/> and every source-generated event handler discovered in the
    /// loaded assemblies. Call once at startup. Host-agnostic — the same call works on the Rask Server and WASM hosts.
    /// </summary>
    /// <remarks>
    /// <see cref="CqrsOptions"/> reads the <c>Rask:Cqrs</c> configuration section first and then
    /// <paramref name="configure"/>, so code wins. Unlike every other Rask section it is read <b>here, while
    /// registering</b>, like the handlers it adds, which cannot change once the container is built. It comes from the host builder's configuration as it stands at this call —
    /// appsettings, environment variables and user secrets are all loaded by then — and a container that is not a
    /// host (a test, a browser app) reads none.
    /// </remarks>
    public static IServiceCollection AddRaskCqrs(this IServiceCollection services, Action<CqrsOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Idempotent: a second call (e.g. a shared library and the app host both register) is a no-op,
        // so handlers aren't double-registered and the first call's options win consistently. The
        // execution snapshot is registered by this method alone, so it doubles as the marker.
        if (services.Any(static d => d.ServiceType == typeof(CqrsExecutionOptions)))
        {
            return services;
        }

        var options = new CqrsOptions();
        ApplyConfiguration(options, HostConfiguration(services));
        configure?.Invoke(options);
        options.Validate();

        // The dispatcher is transient so it captures whatever provider resolves it (the per-session
        // scope on Server, the root scope on WASM); it holds no per-session state.
        services.TryAddTransient<LocalDispatcher>();
        services.TryAddTransient<IDispatcher>(static sp => sp.GetRequiredService<LocalDispatcher>());

        AddEvents(services, options);

        // Apply the generated handler registrations (populated by [ModuleInitializer]s at module load). A handler is
        // cheap and stateless, so each is transient.
        CqrsRegistry.ApplyRegistrations(services, ServiceLifetime.Transient);

        return services;
    }

    private static void AddEvents(IServiceCollection services, CqrsOptions options)
    {
        var execution = new CqrsExecutionOptions
        {
            PublishStrategy = options.EventPublishStrategy,
            StopOnFirstException = options.StopOnFirstEventException,
        };

        services.TryAddSingleton(execution);

        // Dispatcher has no provider of its own outside work in progress. Two hooks, because neither covers
        // everything: the hosted service runs before anything is dispatched but only in a host, and DispatcherRoot
        // covers every container — a browser app, a test — but only once something resolves a dispatcher.
        services.TryAddSingleton<DispatcherRoot>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, DispatcherStart>());
    }

    /// <summary>Reads the <c>Rask:Cqrs</c> section onto <paramref name="options"/>, key by key.</summary>
    /// <remarks>
    /// Parsed by hand rather than bound: this package runs in the browser too, and two scalars do not warrant putting
    /// the configuration binder into every WASM bundle that publishes an event.
    /// </remarks>
    internal static void ApplyConfiguration(CqrsOptions options, IConfiguration? configuration)
    {
        if (configuration is null)
        {
            return;
        }

        var section = configuration.GetSection("Rask:Cqrs");
        Retired(section, "HandlerLifetime");
        Retired(section, "ValidateRequests");

        if (section[nameof(CqrsOptions.EventPublishStrategy)] is { Length: > 0 } strategy)
        {
            options.EventPublishStrategy =
                ParseName<EventPublishStrategy>(strategy, nameof(CqrsOptions.EventPublishStrategy));
        }

        if (section[nameof(CqrsOptions.StopOnFirstEventException)] is { Length: > 0 } stop)
        {
            options.StopOnFirstEventException = ParseBool(stop, nameof(CqrsOptions.StopOnFirstEventException));
        }
    }

    // A key the retired queries and commands read: left in place it would read as if it still decided something.
    private static void Retired(IConfigurationSection section, string key)
    {
        if (section[key] is { Length: > 0 })
        {
            throw new InvalidOperationException(
                $"Rask:Cqrs:{key} is retired with Rask.Cqrs' queries and commands, and nothing reads it any more; delete it "
                + "from the configuration.");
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
                $"Rask:Cqrs:{key} is '{value}'; use one of: {string.Join(", ", Enum.GetNames<TEnum>())}.");

    private static bool ParseBool(string value, string key) =>
        bool.TryParse(value, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Rask:Cqrs:{key} is '{value}'; use true or false.");
}
