// RASK014 tells you to build a component with a chain, because a chain routes through GetOrCreate and
// that is what gives the component an identity the runtime can reconcile across renders. Every `new`
// below constructs a ROOT — the component nothing else renders — from a runtime constructor argument
// (the tree factory, the app instance). There is no parent render context for a
// chain to route through, and a chain carries properties and DI services, not runtime constructor
// arguments. So the rule does not apply to this file, and it says so once here rather than six times.
#pragma warning disable RASK014

using Rask.Core;
using Rask.Core.Live;

namespace Rask.Testing;

public partial class Rendered
{
    /// <summary>
    ///     Draws <paramref name="component" />, any component of the app, and hands back what it shows and a way to act on it.
    ///     <see cref="Rendered{T}.Instance" /> is the component itself.
    /// </summary>
    /// <typeparam name="T">The component's type, inferred from <paramref name="component" />.</typeparam>
    /// <param name="component">The component under test.</param>
    /// <param name="services">
    ///     Services available to the component (constructor-injected framework services, your own
    ///     registrations). Defaults to an empty provider.
    /// </param>
    public static Rendered<T> Render<T>(T component, IServiceProvider? services = null)
        where T : Component
    {
        ArgumentNullException.ThrowIfNull(component);
        return new Rendered<T>(new TestRoot(() => component), component, services ?? EmptyServices);
    }

    /// <summary>
    ///     Draws what <paramref name="factory" /> builds, asked again at every drawing, so a changed value reaches the component:
    ///     <c>Rendered.Render(() => Counter.Step(step))</c>. <c>null</c> takes the component off the page.
    /// </summary>
    /// <param name="factory">Builds the component under test; invoked once per render.</param>
    /// <param name="services">
    ///     Services available to the component (constructor-injected framework services, your own
    ///     registrations). Defaults to an empty provider.
    /// </param>
    public static Rendered Render(Func<Component?> factory, IServiceProvider? services = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        return new Rendered(new TestRoot(factory), services ?? EmptyServices);
    }

    /// <summary>
    ///     Draws <paramref name="app" /> with the whole document round it, for a test of the title, the language or the head.
    /// </summary>
    /// <typeparam name="T">The app root's type, inferred from <paramref name="app" />.</typeparam>
    /// <param name="app">The root component the host would mount.</param>
    /// <param name="services">
    ///     Services available to the app. Defaults to an empty provider.
    /// </param>
    public static Rendered<T> RenderDocument<T>(T app, IServiceProvider? services = null)
        where T : Component
    {
        ArgumentNullException.ThrowIfNull(app);

        // The same wrapper Rask.Server / Rask.Wasm install: it composes the shell from the
        // app's Shell / HtmlLang / BodyClass and catches anything the subtree throws. Going through it
        // rather than reimplementing the composition is the point — a test asserts what a browser gets.
        return new Rendered<T>(new RootErrorBoundary(app), app, services ?? EmptyServices);
    }

    private static readonly IServiceProvider EmptyServices = new EmptyServiceProvider();

    // An empty provider (resolves nothing) — the default when a test's component injects no services.
    // A tiny local type instead of Microsoft.Extensions.DependencyInjection.BuildServiceProvider, so the
    // shipped package takes no DI package dependency (Core already provides IServiceProvider).
    private sealed class EmptyServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}
