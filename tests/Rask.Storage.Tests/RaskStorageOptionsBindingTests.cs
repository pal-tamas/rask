using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Rask.Storage.Tests;

// #1080: StorageOptions come from Rask:Storage first and the AddRaskStorage callback second, like every other Rask area,
// and a bad value stops the host's start naming the section.
public sealed class RaskStorageOptionsBindingTests
{
    [Fact]
    public void The_Rask_Storage_section_sets_the_provider_and_its_settings()
    {
        using var provider = Provider(new()
        {
            ["Rask:Storage:Provider"] = "Azure",
            ["Rask:Storage:MaxFileSize"] = "1048576",
            ["Rask:Storage:Prefix"] = "myapp/",
            ["Rask:Storage:Azure:ConnectionString"] = "UseDevelopmentStorage=true",
            ["Rask:Storage:Azure:Container"] = "files",
        });

        var options = provider.GetRequiredService<StorageOptions>();

        Assert.Equal(StorageProvider.Azure, options.Provider);
        Assert.Equal(1048576, options.MaxFileSize);
        Assert.Equal("myapp/", options.Prefix);
        Assert.Equal("files", options.Azure.Container);
    }

    [Fact]
    public void The_callback_wins_over_the_section()
    {
        using var provider = Provider(
            new() { ["Rask:Storage:MaxFileSize"] = "1048576" },
            o => o.MaxFileSize = 2048);

        Assert.Equal(2048, provider.GetRequiredService<StorageOptions>().MaxFileSize);
    }

    [Theory]
    [InlineData("Rask:Storage:Provider", "Dropbox", "Rask__Storage__Provider")]
    [InlineData("Rask:Storage:Provider", "1", "Rask__Storage__Provider")]
    [InlineData("Rask:Storage:MaxFileSize", "-5", "MaxFileSize")]
    public void An_invalid_value_fails_the_start_naming_the_section(string key, string value, string named)
    {
        using var provider = Provider(new() { [key] = value });

        var ex = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<StorageOptions>>().Value);

        Assert.Contains("Rask:Storage", ex.Message);
        Assert.Contains(named, ex.Message);
    }

    [Fact]
    public void A_top_level_Storage_section_is_not_read()
    {
        using var provider = Provider(new()
        {
            ["Storage:Provider"] = "S3",
            ["Storage:MaxFileSize"] = "1048576",
        });

        var options = provider.GetRequiredService<StorageOptions>();

        Assert.Equal(StorageProvider.Database, options.Provider);
        Assert.Equal(StorageOptions.DefaultMaxFileSize, options.MaxFileSize);
    }

    private static ServiceProvider Provider(
        Dictionary<string, string?> settings, Action<StorageOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
        services.AddRaskStorage<StorageDbContext>(configure);
        services.AddDbContextFactory<StorageDbContext>(o => o.UseSqlite("Data Source=:memory:")); // the default provider's
        return services.BuildServiceProvider();
    }
}
