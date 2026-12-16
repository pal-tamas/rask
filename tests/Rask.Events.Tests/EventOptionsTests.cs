using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Rask.EventTests;

// Configuration-validation coverage for EventOptions: the Validate() enum check that AddRaskEvents runs at registration
// time, the Rask:Events section it reads while it registers, and the retired Rask:Cqrs section it refuses.
public class EventOptionsTests
{
    [Fact]
    public void An_invalid_publish_strategy_is_rejected() =>
        Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddRaskEvents(o => o.EventPublishStrategy = (EventPublishStrategy)99));

    [Fact]
    public void Rask_Events_sets_how_an_events_handlers_run()
    {
        var services = Host(new() { ["Rask:Events:EventPublishStrategy"] = "WhenAll", ["Rask:Events:StopOnFirstEventException"] = "false" });

        services.AddRaskEvents();

        var execution = Execution(services);
        Assert.Equal(EventPublishStrategy.WhenAll, execution.PublishStrategy);
        Assert.False(execution.StopOnFirstException);
    }

    [Fact]
    public void The_callback_wins_over_the_Rask_Events_section()
    {
        var services = Host(new() { ["Rask:Events:EventPublishStrategy"] = "WhenAll" });

        services.AddRaskEvents(o => o.EventPublishStrategy = EventPublishStrategy.Sequential);

        Assert.Equal(EventPublishStrategy.Sequential, Execution(services).PublishStrategy);
    }

    [Theory]
    [InlineData("Forever")]
    [InlineData("7")]
    public void A_value_that_names_nothing_is_refused_naming_the_key(string value)
    {
        var services = Host(new() { ["Rask:Events:EventPublishStrategy"] = value });

        var error = Assert.Throws<InvalidOperationException>(() => services.AddRaskEvents());

        Assert.Contains("Rask:Events:EventPublishStrategy", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("EventPublishStrategy", "WhenAll")]
    [InlineData("HandlerLifetime", "Scoped")]
    public void A_key_left_in_the_retired_Rask_Cqrs_section_is_refused_naming_it(string key, string value)
    {
        var services = Host(new() { ["Rask:Cqrs:" + key] = value });

        var error = Assert.Throws<InvalidOperationException>(() => services.AddRaskEvents());

        Assert.Contains("Rask:Cqrs:" + key + " is retired", error.Message, StringComparison.Ordinal);
        Assert.Contains("Rask:Events", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_container_that_is_not_a_host_reads_no_configuration()
    {
        // An IConfiguration registered as a service is not readable while registering — only the host builder's
        // context is — so a bare container keeps the defaults, and a retired key there refuses nothing.
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(Configuration(new() { ["Rask:Events:EventPublishStrategy"] = "WhenAll", ["Rask:Cqrs:HandlerLifetime"] = "Scoped" }));

        services.AddRaskEvents();

        Assert.Equal(EventPublishStrategy.Sequential, Execution(services).PublishStrategy);
    }

    [Fact]
    public void An_event_handler_is_registered_transient()
    {
        var services = new ServiceCollection();

        services.AddRaskEvents();

        var handler = services.First(d => d.ImplementationType == typeof(PingedHandlerA));
        Assert.Equal(ServiceLifetime.Transient, handler.Lifetime);
    }

    private static EventExecutionOptions Execution(IServiceCollection services) =>
        (EventExecutionOptions)services.Single(d => d.ServiceType == typeof(EventExecutionOptions)).ImplementationInstance!;

    // What HostApplicationBuilder and WebApplicationBuilder put in the collection before any AddX runs.
    private static ServiceCollection Host(Dictionary<string, string?> settings)
    {
        var services = new ServiceCollection();
        services.AddSingleton(new HostBuilderContext(new Dictionary<object, object>())
        {
            Configuration = Configuration(settings),
        });
        return services;
    }

    private static IConfiguration Configuration(Dictionary<string, string?> settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
}
