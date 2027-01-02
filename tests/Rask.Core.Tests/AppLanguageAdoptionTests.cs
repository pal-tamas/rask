using System.Reflection;

namespace Rask.Core.Tests;

// What an app's tests adopt of its language: Rask:Cultures from the environment, appsettings.Test.json and
// appsettings.json — where an app says it — under the code's override (AddRask(culture: …), written into the app's
// assembly as AssemblyMetadata), as the app itself reads them as it starts.
public sealed class AppLanguageAdoptionTests : IDisposable
{
    private static readonly Func<string, string?> NoEnvironment = static _ => null;

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("rask-language-");

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public void An_app_that_names_no_language_leaves_the_process_s_culture_alone()
    {
        Settings("appsettings.json", """{ "Rask": { "TimeZone": "Europe/Budapest" } }""");

        var language = AppLanguageAdoption.Read([], _folder.FullName, NoEnvironment);

        Assert.Null(language);
    }

    [Fact]
    public void Appsettings_name_the_language_as_the_first_of_the_app_s_cultures()
    {
        Settings("appsettings.json", """
            {
              // as `rask new` writes it
              "Rask": { "Cultures": [ "hu", "en" ], },
            }
            """);

        var language = AppLanguageAdoption.Read([], _folder.FullName, NoEnvironment);

        Assert.Equal("hu", language);
    }

    [Fact]
    public void A_default_culture_named_in_the_object_form_wins_over_the_first_listed()
    {
        Settings("appsettings.json", """{ "rask": { "cultures": { "SupportedCultures": [ "en", "hu" ], "DefaultCulture": "hu" } } }""");

        var language = AppLanguageAdoption.Read([], _folder.FullName, NoEnvironment);

        Assert.Equal("hu", language);
    }

    [Fact]
    public void The_object_form_s_first_listed_language_is_the_default_where_it_names_none()
    {
        Settings("appsettings.json", """{ "Rask": { "Cultures": { "SupportedCultures": [ "de", "en" ] } } }""");

        var language = AppLanguageAdoption.Read([], _folder.FullName, NoEnvironment);

        Assert.Equal("de", language);
    }

    [Fact]
    public void The_test_environment_s_file_and_then_the_environment_win_over_appsettings()
    {
        Settings("appsettings.json", """{ "Rask": { "Cultures": [ "en" ] } }""");
        Settings("appsettings.Test.json", """{ "Rask": { "Cultures": [ "de" ] } }""");
        Func<string, string?> environment = static name => name == "Rask__Cultures__0" ? "hu" : null;

        var fromFile = AppLanguageAdoption.Read([], _folder.FullName, NoEnvironment);
        var fromEnvironment = AppLanguageAdoption.Read([], _folder.FullName, environment);

        Assert.Equal("de", fromFile);
        Assert.Equal("hu", fromEnvironment);
    }

    [Fact]
    public void The_language_the_app_s_code_names_overrides_its_appsettings()
    {
        Settings("appsettings.json", """{ "Rask": { "Cultures": [ "en" ] } }""");
        AssemblyMetadataAttribute[] metadata = [new("Rask:Culture", "hu")];

        var language = AppLanguageAdoption.Read(metadata, _folder.FullName, NoEnvironment);

        Assert.Equal("hu", language);
    }

    private void Settings(string name, string json) => File.WriteAllText(Path.Combine(_folder.FullName, name), json);
}
