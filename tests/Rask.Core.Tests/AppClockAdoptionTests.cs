using System.Reflection;

namespace Rask.Core.Tests;

// What an app's tests adopt of its clock: the code's constants (written into the app's assembly as AssemblyMetadata),
// else the environment, appsettings.Test.json and appsettings.json — as the app itself reads them as it starts.
public sealed class AppClockAdoptionTests : IDisposable
{
    private static readonly Func<string, string?> NoEnvironment = static _ => null;

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("rask-clock-");

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public void An_app_that_says_nothing_of_its_clock_leaves_moments_as_the_UTC_instant()
    {
        AssemblyMetadataAttribute[] metadata = [];

        var clock = AppClockAdoption.Read(metadata, _folder.FullName, NoEnvironment);

        Assert.Equal(new AppClockSettings(null, null), clock);
    }

    [Fact]
    public void The_app_s_code_names_its_clock_through_its_assembly_metadata()
    {
        AssemblyMetadataAttribute[] metadata = [new("Rask:TimeZone", "Europe/Budapest"), new("Rask:StoredTimes", "Local")];

        var clock = AppClockAdoption.Read(metadata, _folder.FullName, NoEnvironment);

        Assert.Equal(new AppClockSettings("Europe/Budapest", StoredTimes.Local), clock);
    }

    [Fact]
    public void The_app_s_code_wins_over_its_appsettings()
    {
        Settings("appsettings.json", """{ "Rask": { "TimeZone": "Europe/Vienna", "StoredTimes": "Utc" } }""");
        AssemblyMetadataAttribute[] metadata = [new("Rask:StoredTimes", "Local")];

        var clock = AppClockAdoption.Read(metadata, _folder.FullName, NoEnvironment);

        Assert.Equal(new AppClockSettings("Europe/Vienna", StoredTimes.Local), clock);
    }

    [Fact]
    public void Appsettings_name_the_clock_where_the_code_does_not_the_test_environment_s_file_first()
    {
        Settings("appsettings.json", """
            {
              // as `rask new` writes it
              "Rask": { "TimeZone": "Europe/Budapest", "StoredTimes": "Utc", },
            }
            """);
        Settings("appsettings.Test.json", """{ "rask": { "storedTimes": "local" } }""");

        var clock = AppClockAdoption.Read([], _folder.FullName, NoEnvironment);

        Assert.Equal(new AppClockSettings("Europe/Budapest", StoredTimes.Local), clock);
    }

    [Fact]
    public void The_environment_wins_over_the_appsettings_files()
    {
        Settings("appsettings.json", """{ "Rask": { "TimeZone": "Europe/Budapest", "StoredTimes": "Local" } }""");
        Func<string, string?> environment = static name => name == "Rask__StoredTimes" ? "Utc" : null;

        var clock = AppClockAdoption.Read([], _folder.FullName, environment);

        Assert.Equal(new AppClockSettings("Europe/Budapest", StoredTimes.Utc), clock);
    }

    [Fact]
    public void A_setting_that_is_neither_Local_nor_Utc_is_refused_naming_the_key()
    {
        Settings("appsettings.json", """{ "Rask": { "StoredTimes": "Wall" } }""");

        var refused = Assert.Throws<InvalidOperationException>(() => AppClockAdoption.Read([], _folder.FullName, NoEnvironment));

        Assert.StartsWith("Rask:StoredTimes is 'Wall'", refused.Message, StringComparison.Ordinal);
    }

    private void Settings(string name, string json) => File.WriteAllText(Path.Combine(_folder.FullName, name), json);
}
