using Microsoft.Extensions.Configuration;

namespace Rask.Server.Tests.App;

/// <summary>appsettings.json's <c>Rask:StoredTimes</c>, which a RaskApp reads where its code chooses nothing.</summary>
public sealed class ClockSettingsTests
{
    [Theory]
    [InlineData("Local", StoredTimes.Local)]
    [InlineData("local", StoredTimes.Local)]
    [InlineData("Utc", StoredTimes.Utc)]
    public void The_setting_names_how_the_database_keeps_moments(string text, StoredTimes expected)
    {
        var configuration = Configuration(text);

        var stored = ClockSettings.StoredTimesOf(configuration);

        Assert.Equal(expected, stored);
    }

    [Fact]
    public void No_setting_leaves_the_choice_to_the_code_and_then_to_UTC()
    {
        var configuration = Configuration(null);

        var stored = ClockSettings.StoredTimesOf(configuration);

        Assert.Null(stored);
    }

    [Theory]
    [InlineData("Wall")]
    [InlineData("7")]
    public void A_setting_that_is_neither_is_refused_naming_the_key(string text)
    {
        var configuration = Configuration(text);

        var refused = Assert.Throws<InvalidOperationException>(() => ClockSettings.StoredTimesOf(configuration));

        Assert.StartsWith($"Rask:StoredTimes is '{text}'", refused.Message, StringComparison.Ordinal);
    }

    private static IConfiguration Configuration(string? stored) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:StoredTimes"] = stored }).Build();
}
