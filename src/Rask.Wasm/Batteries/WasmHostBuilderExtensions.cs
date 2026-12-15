using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Rask.Wasm;

namespace Rask;

/// <summary>
/// The browser batteries: every one this host brings is on, and this is where an app
/// says which it does without.
/// </summary>
/// <remarks>
/// An extension on the existing <see cref="WasmHostBuilder"/> rather than a second entry point. A WASM
/// <c>Program.cs</c> was never the three-hundred-line problem the server's was — <c>CreateDefault</c> plus
/// <c>RunAsync</c> is already short — so what was missing here is the batteries, not a new way to start.
/// </remarks>
public static class WasmHostBuilderExtensions
{
    // Keyed on the builder, not a static field: a browser process hosts exactly one app, so a static
    // would work in production and quietly fail in a test that builds two.
    private static readonly ConditionalWeakTable<WasmHostBuilder, RaskWasmOptions> Options = new();

    /// <summary>Says which batteries this app does without.</summary>
    /// <example>
    /// <code>
    /// var host = WasmHostBuilder.CreateDefault();
    ///
    /// host.Configure(c => c.Ui.Off());
    ///
    /// await host.Run&lt;App&gt;();
    /// </code>
    /// </example>
    public static WasmHostBuilder Configure(this WasmHostBuilder host, Action<RaskWasmOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(configure);

        configure(Options.GetOrCreateValue(host));
        return host;
    }

    // Whether the kit is applied to the document — read by RunAsync, which knows the App's assembly.
    internal static bool UiEnabled(WasmHostBuilder host) =>
        !Options.TryGetValue(host, out var configured) || configured.Ui.Enabled;

    // How long the session waits for a handler's page. A negative value is no wait, as zero is.
    internal static TimeSpan HandlerBudget(WasmHostBuilder host) =>
        Options.TryGetValue(host, out var configured)
            ? configured.HandlerQuiescenceTimeout
            : new RaskWasmOptions().HandlerQuiescenceTimeout;

    internal static ToastOptions Toasts(WasmHostBuilder host) =>
        Options.TryGetValue(host, out var configured) ? configured.Toasts : new ToastOptions();

    // Applied by the host just before it builds the provider, so everything Program.cs said has been said.
    // An app that never called Configure has no entry here and gets the defaults — every battery on.
    internal static void Wire(WasmHostBuilder host, IServiceCollection services)
    {
        var options = Options.TryGetValue(host, out var configured) ? configured : new RaskWasmOptions();

        // Events are always on: a browser app publishes and hears them as a server app does.
        services.AddRaskEvents();

        // [OffThread] calls go to a worker of their own; an app that makes none never starts it.
        OffThreadWiring.Add(services, options.OffThread);

        // An [OffThread] argument the app wrote rules for — DataAnnotations, an AbstractValidator<T> — is checked on the
        // page before the call leaves for the worker, which has none of the app's validators.
        services.AddRaskPayloadValidation();
    }
}
