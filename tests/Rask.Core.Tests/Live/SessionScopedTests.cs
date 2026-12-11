using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;

namespace Rask.Core.Tests.Live;

/// <summary>
///     The scoped services that are the live session's: an event's scope is handed the session's own instance — or the
///     view a forward makes of it — and builds them as registered in the session's own scope.
/// </summary>
public sealed class SessionScopedTests
{
    [Fact]
    public void An_event_is_handed_the_sessions_own_instance()
    {
        var services = new ServiceCollection().AddScoped<Basket>();
        SessionScoped.Since(services, 0);
        using var provider = services.BuildServiceProvider();
        using var session = provider.CreateScope();
        using var e = provider.CreateScope();
        e.ServiceProvider.GetRequiredService<EventScopeLink>().Session = session.ServiceProvider;

        var handed = e.ServiceProvider.GetRequiredService<Basket>();

        Assert.Same(session.ServiceProvider.GetRequiredService<Basket>(), handed);
    }

    [Fact]
    public void The_sessions_own_scope_builds_it_with_the_factory_it_was_registered_with()
    {
        var services = new ServiceCollection().AddScoped(_ => new Basket { Label = "from the factory" });
        SessionScoped.Since(services, 0);
        using var provider = services.BuildServiceProvider();
        using var session = provider.CreateScope();

        var made = session.ServiceProvider.GetRequiredService<Basket>();

        Assert.Equal("from the factory", made.Label);
    }

    [Fact]
    public void An_event_is_handed_the_view_a_forward_makes_of_the_sessions_instance()
    {
        var services = new ServiceCollection().AddScoped<ITray, Tray>();
        SessionScoped.Since(services, 0, new Dictionary<Type, Func<object, object>> { [typeof(ITray)] = static tray => new TrayView((ITray)tray) });
        using var provider = services.BuildServiceProvider();
        using var session = provider.CreateScope();
        using var e = provider.CreateScope();
        e.ServiceProvider.GetRequiredService<EventScopeLink>().Session = session.ServiceProvider;

        var handed = e.ServiceProvider.GetRequiredService<ITray>();

        var view = Assert.IsType<TrayView>(handed);
        Assert.Same(session.ServiceProvider.GetRequiredService<ITray>(), view.Inner);
    }

    [Fact]
    public void A_disposable_instance_with_no_forward_is_refused_to_an_event()
    {
        var services = new ServiceCollection().AddScoped<Tray>();
        SessionScoped.Since(services, 0);
        using var provider = services.BuildServiceProvider();
        using var session = provider.CreateScope();
        using var e = provider.CreateScope();
        e.ServiceProvider.GetRequiredService<EventScopeLink>().Session = session.ServiceProvider;

        var refused = Assert.Throws<InvalidOperationException>(() => e.ServiceProvider.GetRequiredService<Tray>());

        Assert.Contains("disposable", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Singletons_keyed_services_and_registrations_before_the_hosts_are_left_as_they_are()
    {
        var services = new ServiceCollection();
        services.AddScoped<Basket>();
        services.AddSingleton<Tray>();
        services.AddKeyedScoped<Basket>("spare");

        SessionScoped.Since(services, 1);

        Assert.DoesNotContain(services, SessionScoped.Is);
        Assert.Single(services, d => d.ServiceType == typeof(EventScopeLink));
    }

    [Fact]
    public void A_registration_already_the_sessions_is_not_wrapped_again()
    {
        var services = new ServiceCollection().AddScoped<Basket>();
        SessionScoped.Since(services, 0);
        var marked = services[0];

        SessionScoped.Since(services, 0);

        Assert.Same(marked, services[0]);
        Assert.True(SessionScoped.Is(marked));
        Assert.Single(services, d => d.ServiceType == typeof(EventScopeLink));
    }

    private interface ITray
    {
        string Name { get; }
    }

    private sealed class Basket
    {
        public string Label { get; init; } = "new";
    }

    private sealed class Tray : ITray, IDisposable
    {
        public string Name => "tray";

        public void Dispose()
        {
            // Nothing to free: what matters is that it is disposable.
        }
    }

    private sealed class TrayView(ITray inner) : ITray
    {
        public ITray Inner => inner;

        public string Name => inner.Name;
    }
}
