using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Api.Tests;

// ApiOptions come from Rask:Api first and the AddRaskApi callback second.
public sealed class ApiOptionsBindingTests
{
    [Fact]
    public void The_Rask_Api_section_sets_the_options()
    {
        using var provider = Provider(new()
        {
            ["Rask:Api:Controllers"] = "true",
            ["Rask:Api:NotFound"] = "false",
        });

        var options = provider.GetRequiredService<ApiOptions>();

        Assert.True(options.Controllers);
        Assert.False(options.NotFound);
    }

    [Fact]
    public void Controllers_are_off_until_the_app_turns_them_on()
    {
        using var provider = Provider(new());

        var options = provider.GetRequiredService<ApiOptions>();

        Assert.False(options.Controllers);
        Assert.True(options.NotFound);
    }

    [Fact]
    public void The_callback_wins_over_the_section()
    {
        using var provider = Provider(new() { ["Rask:Api:Controllers"] = "false" }, o => o.Controllers = true);

        var options = provider.GetRequiredService<ApiOptions>();

        Assert.True(options.Controllers);
    }

    [Fact]
    public void A_top_level_Api_section_is_not_read()
    {
        using var provider = Provider(new() { ["Api:Controllers"] = "true" });

        var options = provider.GetRequiredService<ApiOptions>();

        Assert.False(options.Controllers);
    }

    private static ServiceProvider Provider(Dictionary<string, string?> settings, Action<ApiOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddRaskApi(configure);
        return services.BuildServiceProvider();
    }
}
