using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rask.Core.Tests;

// The list the generated [ModuleInitializer]s hand over: the app's own classes its pages and components ask for. Each
// assembly's set is a group keyed by its generated type, so running an initializer again (a hot reload, a test host
// built twice in one process) replaces the group instead of adding a second copy of it.
public sealed class AppServiceRegistryTests
{
    [Fact]
    public void A_group_installed_twice_registers_its_classes_once()
    {
        var key = new object();
        var services = new ServiceCollection();

        AppServiceRegistry.Replace(key, static s => s.Add(ServiceDescriptor.Scoped<RegistryTally, RegistryTally>()));
        AppServiceRegistry.Replace(key, static s => s.Add(ServiceDescriptor.Scoped<RegistryTally, RegistryTally>()));
        AppServiceRegistry.AddTo(services);

        Assert.Single(services, static d => d.ServiceType == typeof(RegistryTally));
    }

    [Fact]
    public void A_group_installed_again_takes_the_place_of_the_one_before()
    {
        var key = new object();
        var services = new ServiceCollection();

        AppServiceRegistry.Replace(key, static s => s.TryAddScoped<RegistryTally>());
        AppServiceRegistry.Replace(key, static s => s.TryAddScoped<RegistryLedger>());
        AppServiceRegistry.AddTo(services);

        Assert.DoesNotContain(services, static d => d.ServiceType == typeof(RegistryTally));
        Assert.Contains(services, static d => d.ServiceType == typeof(RegistryLedger));
    }

    [Fact]
    public void Every_assembly_s_group_is_applied()
    {
        var services = new ServiceCollection();

        AppServiceRegistry.Replace(new object(), static s => s.TryAddScoped<RegistryTally>());
        AppServiceRegistry.Replace(new object(), static s => s.TryAddScoped<RegistryLedger>());
        AppServiceRegistry.AddTo(services);

        Assert.Contains(services, static d => d.ServiceType == typeof(RegistryTally) && d.Lifetime == ServiceLifetime.Scoped);
        Assert.Contains(services, static d => d.ServiceType == typeof(RegistryLedger) && d.Lifetime == ServiceLifetime.Scoped);
    }

    [Fact]
    public void A_class_the_app_registered_itself_keeps_its_own_registration()
    {
        var own = new RegistryTally();
        var services = new ServiceCollection().AddSingleton(own);

        AppServiceRegistry.Replace(new object(), static s => s.TryAddScoped<RegistryTally>());
        AppServiceRegistry.AddTo(services);

        var descriptor = Assert.Single(services, static d => d.ServiceType == typeof(RegistryTally));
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
}

public sealed class RegistryTally;

public sealed class RegistryLedger;
