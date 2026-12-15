using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rask.Core.Tests;

// The list the generated [ModuleInitializer]s hand over: the app's own classes its pages and components ask for. Each
// assembly's set is a group keyed by its generated type, so running an initializer again (a hot reload, a test host
// built twice in one process) replaces the group instead of adding a second copy of it.
//
// The registry is process-wide: each test registers classes no other test names, and empties its groups when done.
public sealed class AppServiceRegistryTests
{
    [Fact]
    public void A_group_installed_twice_registers_its_classes_once()
    {
        using var group = new Group();
        var services = new ServiceCollection();

        group.Install(static s => s.Add(ServiceDescriptor.Scoped<TwiceTally, TwiceTally>()));
        group.Install(static s => s.Add(ServiceDescriptor.Scoped<TwiceTally, TwiceTally>()));
        AppServiceRegistry.AddTo(services);

        Assert.Single(services, static d => d.ServiceType == typeof(TwiceTally));
    }

    [Fact]
    public void A_group_installed_again_takes_the_place_of_the_one_before()
    {
        using var group = new Group();
        var services = new ServiceCollection();

        group.Install(static s => s.TryAddScoped<ReplacedTally>());
        group.Install(static s => s.TryAddScoped<ReplacingTally>());
        AppServiceRegistry.AddTo(services);

        Assert.DoesNotContain(services, static d => d.ServiceType == typeof(ReplacedTally));
        Assert.Contains(services, static d => d.ServiceType == typeof(ReplacingTally));
    }

    [Fact]
    public void Every_assembly_s_group_is_applied()
    {
        using var first = new Group();
        using var second = new Group();
        var services = new ServiceCollection();

        first.Install(static s => s.TryAddScoped<FirstAssemblyTally>());
        second.Install(static s => s.TryAddScoped<SecondAssemblyTally>());
        AppServiceRegistry.AddTo(services);

        Assert.Contains(services, static d => d.ServiceType == typeof(FirstAssemblyTally) && d.Lifetime == ServiceLifetime.Scoped);
        Assert.Contains(services, static d => d.ServiceType == typeof(SecondAssemblyTally) && d.Lifetime == ServiceLifetime.Scoped);
    }

    [Fact]
    public void A_class_the_app_registered_itself_keeps_its_own_registration()
    {
        using var group = new Group();
        var own = new OwnTally();
        var services = new ServiceCollection().AddSingleton(own);

        group.Install(static s => s.TryAddScoped<OwnTally>());
        AppServiceRegistry.AddTo(services);

        var descriptor = Assert.Single(services, static d => d.ServiceType == typeof(OwnTally));
        Assert.Same(own, descriptor.ImplementationInstance);
    }

    [Fact]
    public void Nothing_is_a_group_key_or_a_registration()
    {
        var key = new object();

        var noKey = Record.Exception(() => AppServiceRegistry.Replace(null!, static _ => { }));
        var noRegistration = Record.Exception(() => AppServiceRegistry.Replace(key, null!));

        Assert.IsType<ArgumentNullException>(noKey);
        Assert.IsType<ArgumentNullException>(noRegistration);
    }

    // One assembly's group, emptied again when the test is done.
    private sealed class Group : IDisposable
    {
        private readonly object _key = new();

        public void Install(Action<IServiceCollection> register) => AppServiceRegistry.Replace(_key, register);

        public void Dispose() => AppServiceRegistry.Replace(_key, static _ => { });
    }

    private sealed class TwiceTally;

    private sealed class ReplacedTally;

    private sealed class ReplacingTally;

    private sealed class FirstAssemblyTally;

    private sealed class SecondAssemblyTally;

    private sealed class OwnTally;
}
