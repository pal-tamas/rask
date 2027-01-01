using System.Diagnostics;
using System.Text.Json;

namespace Rask.Wasm.Tasks.Tests;

/// <summary>
///     Evaluates <c>Rask.Wasm.targets</c> for real against an app's <c>wwwroot/appsettings.json</c>: the languages
///     its <c>Rask:Cultures</c> names are what the bundle is built with, and decide whether ICU ships.
/// </summary>
public sealed class CulturesFromAppSettingsTests
{
    [Fact]
    public async Task A_language_other_than_english_ships_ICU()
    {
        using var app = new TempApp("""{ /* the languages */ "Rask": { "Cultures": [ "en", "hu" ] } }""");

        var properties = await app.Evaluate();

        Assert.Equal("en,hu", properties["_RaskCultures"]);
        Assert.Equal("true", properties["RaskGlobalization"]);
        Assert.Equal("false", properties["InvariantGlobalization"]);
        Assert.Equal("false", properties["PredefinedCulturesOnly"]);
    }

    // The SDK's loader takes one of three files by the visitor's browser, so Hungarian was written as English in an English one.
    [Theory]
    [InlineData("\"en\", \"de\", \"fr-FR\"", "icudt_EFIGS.dat")]
    [InlineData("\"en\", \"hu\"", "icudt_no_CJK.dat")]
    [InlineData("\"de\", \"de-AT\"", "icudt_no_CJK.dat")]
    [InlineData("\"en_US\", \"ja\"", "icudt_CJK.dat")]
    [InlineData("\"hu\", \"ja\"", "icudt.dat")]
    public async Task The_culture_data_is_the_file_that_holds_every_language_of_the_app(string cultures, string file)
    {
        using var app = new TempApp($$"""{ "Rask": { "Cultures": [ {{cultures}} ] } }""");

        Assert.Equal(file, (await app.Evaluate())["BlazorIcuDataFileName"]);
    }

    [Fact]
    public async Task Languages_named_in_code_alone_bring_all_the_culture_data_unless_the_app_names_a_file()
    {
        using var app = new TempApp(settings: null);

        Assert.Equal("icudt.dat", (await app.Evaluate("-p:RaskGlobalization=true"))["BlazorIcuDataFileName"]);
        Assert.Equal("icudt_CJK.dat", (await app.Evaluate("-p:RaskGlobalization=true", "-p:BlazorIcuDataFileName=icudt_CJK.dat"))["BlazorIcuDataFileName"]);
        Assert.Equal("", (await app.Evaluate())["BlazorIcuDataFileName"]);
    }

    [Fact]
    public async Task English_alone_ships_no_ICU()
    {
        using var app = new TempApp("""{ "Rask": { "Cultures": [ "en", "en-GB" ] } }""");

        var properties = await app.Evaluate();

        Assert.Equal("en,en-GB", properties["_RaskCultures"]);
        Assert.Equal("false", properties["RaskGlobalization"]);
        Assert.Equal("true", properties["InvariantGlobalization"]);
    }

    [Fact]
    public async Task The_object_form_of_the_section_is_read_too()
    {
        using var app = new TempApp("""{ "Rask": { "Cultures": { "SupportedCultures": [ "de" ], "DefaultCulture": "de" } } }""");

        var properties = await app.Evaluate();

        Assert.Equal("de", properties["_RaskCultures"]);
        Assert.Equal("true", properties["RaskGlobalization"]);
    }

    [Fact]
    public async Task An_app_with_no_settings_file_names_no_language_and_ships_no_ICU()
    {
        using var app = new TempApp(settings: null);

        var properties = await app.Evaluate();

        Assert.Equal("", properties["_RaskCultures"]);
        Assert.Equal("false", properties["RaskGlobalization"]);
    }

    [Fact]
    public async Task Turning_ICU_off_by_hand_is_still_obeyed()
    {
        using var app = new TempApp("""{ "Rask": { "Cultures": [ "hu" ] } }""");

        var properties = await app.Evaluate("-p:RaskGlobalization=false");

        Assert.Equal("false", properties["RaskGlobalization"]);
        Assert.Equal("false", properties["_RaskAppGlobalization"]);
        Assert.Equal("true", properties["_RaskCulturesNeedIcu"]);
    }

    [Fact]
    public async Task English_first_with_no_zone_named_is_missing_its_home_region_s_zone()
    {
        using var app = new TempApp("""{ "Rask": { "Cultures": [ "en", "hu" ] } }""");

        var properties = await app.Evaluate();

        Assert.Equal("en", properties["_RaskHomeLanguage"]);
        Assert.Equal("US", properties["_RaskHomeRegion"]);
        Assert.Equal("true", properties["_RaskHomeZoneMissing"]);
    }

    [Theory]
    [InlineData("pt-BR", "BR")]
    [InlineData("pt", "BR")]
    [InlineData("ru", "RU")]
    [InlineData("en_AU", "AU")]
    public async Task A_first_language_whose_region_keeps_several_zones_needs_one_named(string language, string region)
    {
        using var app = new TempApp($$"""{ "Rask": { "Cultures": [ "{{language}}" ] } }""");

        var properties = await app.Evaluate();

        Assert.Equal(region, properties["_RaskHomeRegion"]);
        Assert.Equal("true", properties["_RaskHomeZoneMissing"]);
    }

    [Theory]
    [InlineData("hu")]
    [InlineData("de")]
    [InlineData("en-GB")]
    [InlineData("es-419")]
    public async Task A_first_language_whose_region_keeps_one_zone_needs_none_named(string language)
    {
        using var app = new TempApp($$"""{ "Rask": { "Cultures": [ "{{language}}", "en" ] } }""");

        var properties = await app.Evaluate();

        Assert.Equal("", properties["_RaskHomeZoneMissing"]);
        Assert.Equal("", properties["_RaskTimeZone"]);
    }

    [Fact]
    public async Task A_zone_named_beside_the_cultures_is_baked_for_the_app_and_needs_no_other()
    {
        using var app = new TempApp("""{ "Rask": { "Cultures": [ "en" ], /* the app's */ "TimeZone": "America/Chicago" } }""");

        var properties = await app.Evaluate();

        Assert.Equal("America/Chicago", properties["_RaskTimeZone"]);
        Assert.Equal("", properties["_RaskHomeZoneMissing"]);
    }

    [Fact]
    public async Task The_check_can_be_turned_off_for_a_zone_named_in_code()
    {
        using var app = new TempApp("""{ "Rask": { "Cultures": [ "en" ] } }""");

        var properties = await app.Evaluate("-p:RaskHomeZoneCheck=false");

        Assert.Equal("US", properties["_RaskHomeRegion"]);
        Assert.Equal("", properties["_RaskHomeZoneMissing"]);
    }

    [Fact]
    public async Task A_missing_zone_fails_the_build_naming_the_region_its_zones_and_the_key()
    {
        using var app = new TempApp("""{ "Rask": { "Cultures": [ "en" ] } }""");

        var (exitCode, output) = await app.Run("_RaskHomeZoneCheck");

        Assert.NotEqual(0, exitCode);
        Assert.Contains("the app's home region is US, which keeps several time zones", output, StringComparison.Ordinal);
        Assert.Contains("America/New_York", output, StringComparison.Ordinal);
        Assert.Contains("\"TimeZone\"", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_named_zone_lets_the_build_through()
    {
        using var app = new TempApp("""{ "Rask": { "Cultures": [ "en" ], "TimeZone": "America/New_York" } }""");

        var (exitCode, output) = await app.Run("_RaskHomeZoneCheck");

        Assert.True(exitCode == 0, output);
    }

    private sealed class TempApp : IDisposable
    {
        private static readonly string _targets = Path.Combine(
            RepoRoot(), "src", "Rask.Wasm", "build", "Rask.Wasm.targets");

        private readonly string _dir = Path.Combine(Path.GetTempPath(), "rask-cultures-" + Guid.NewGuid().ToString("N")[..8]);

        public TempApp(string? settings)
        {
            Directory.CreateDirectory(Path.Combine(_dir, "wwwroot"));
            File.WriteAllText(Path.Combine(_dir, "app.proj"), $"""
                <Project>
                  <PropertyGroup><RaskWasm>true</RaskWasm></PropertyGroup>
                  <Import Project="{_targets}" />
                </Project>
                """);
            if (settings is not null)
            {
                File.WriteAllText(Path.Combine(_dir, "wwwroot", "appsettings.json"), settings);
            }
        }

        public async Task<Dictionary<string, string>> Evaluate(params string[] extra)
        {
            string[] names =
            [
                "_RaskCultures", "_RaskCulturesNeedIcu", "_RaskAppGlobalization", "RaskGlobalization",
                "InvariantGlobalization", "PredefinedCulturesOnly", "BlazorIcuDataFileName",
                "_RaskTimeZone", "_RaskHomeLanguage", "_RaskHomeRegion", "_RaskHomeZoneMissing",
            ];
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = _dir,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.ArgumentList.Add("msbuild");
            start.ArgumentList.Add("app.proj");
            start.ArgumentList.Add("-nologo");
            foreach (var arg in extra)
            {
                start.ArgumentList.Add(arg);
            }

            foreach (var name in names)
            {
                start.ArgumentList.Add("-getProperty:" + name);
            }

            using var process = Process.Start(start)!;
            var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(process.ExitCode == 0, output);

            using var json = JsonDocument.Parse(output);
            return json.RootElement.GetProperty("Properties").EnumerateObject()
                .ToDictionary(p => p.Name, p => p.Value.GetString() ?? "", StringComparer.Ordinal);
        }

        public async Task<(int ExitCode, string Output)> Run(string target)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = _dir,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.ArgumentList.Add("msbuild");
            start.ArgumentList.Add("app.proj");
            start.ArgumentList.Add("-nologo");
            start.ArgumentList.Add("-t:" + target);

            using var process = Process.Start(start)!;
            var output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            return (process.ExitCode, output);
        }

        public void Dispose()
        {
            try { Directory.Delete(_dir, recursive: true); } catch (IOException) { /* best effort */ }
        }

        private static string RepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Rask.slnx")))
            {
                dir = dir.Parent;
            }

            return dir!.FullName;
        }
    }
}
