using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace UiTests;

/// <summary>One line in an app's stylesheet, <c>@import "./vendor/rask-ui/nova.css"</c>, and its build brings the kit's sheets and tells the host.</summary>
public sealed class StylesDeliveryTests : IDisposable
{
    private readonly string _app = Directory.CreateTempSubdirectory("rask-ui-styles-").FullName;

    [Theory]
    [InlineData("nova")]
    [InlineData("vega")]
    public void An_app_that_imports_a_look_gets_every_sheet_it_names_and_the_host_is_told(string look)
    {
        Write($"@import \"./vendor/rask-ui/{look}.css\";\n:root {{ --radius: 0; }}");
        Stale("vendor/rask-ui/older.css");

        var said = Build();

        Assert.Equal(Sheets(Path.Combine(Kit(), "Styles")), Sheets(Path.Combine(_app, "Styles", "vendor", "rask-ui")));
        Assert.Contains("\"Rask.Ui.Stylesheet\"", said, StringComparison.Ordinal);
        // …and the trimmer, so a browser app doesn't download the kit the host would draw with otherwise.
        Assert.Contains("\"Rask.Old.IsDrawnByHost\"", said, StringComparison.Ordinal);
        // The app's own component keeps its sheet; the kit's are no component's.
        Assert.Contains("HomePage.css", said, StringComparison.Ordinal);
        Assert.DoesNotContain("nova.css", said, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/* one day: @import \"./vendor/rask-ui/nova.css\"; */\n@import \"tailwindcss\";")]
    [InlineData("@import \"./vendor/rask-ui.css\";")]
    public void An_app_that_imports_something_else_gets_nothing(string sheet)
    {
        Write(sheet);

        var said = Build();

        Assert.False(Directory.Exists(Path.Combine(_app, "Styles", "vendor", "rask-ui")));
        Assert.DoesNotContain("Rask.Ui.Stylesheet", said, StringComparison.Ordinal);
        Assert.DoesNotContain("Rask.Old.IsDrawnByHost", said, StringComparison.Ordinal);
    }

    public void Dispose() => Directory.Delete(_app, recursive: true);

    private static string Kit([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../src/Rask.Ui"));

    private static List<(string, string)> Sheets(string folder) =>
        [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Select(file => (Path.GetRelativePath(folder, file), File.ReadAllText(file))).Order()];

    private void Stale(string file)
    {
        var path = Path.Combine(_app, "Styles", file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "/* an older kit's */");
    }

    private void Write(string sheet)
    {
        Directory.CreateDirectory(Path.Combine(_app, "Styles"));
        File.WriteAllText(Path.Combine(_app, "Styles", "app.css"), sheet);
        File.WriteAllText(Path.Combine(_app, "HomePage.css"), "p { margin: 0 }");
        File.WriteAllText(Path.Combine(_app, "App.proj"), $"""
            <Project>
              <PropertyGroup>
                <IntermediateOutputPath>obj/</IntermediateOutputPath>
                <RaskTailwindInput>Styles/app.css</RaskTailwindInput>
              </PropertyGroup>
              <Import Project="{Path.Combine(Kit(), "build", "Rask.Ui.targets")}"/>
              <Target Name="BeforeBuild"/>
              <Target Name="Scoped"><ItemGroup><AdditionalFiles Include="**/*.css"/></ItemGroup></Target>
              <Target Name="CoreCompile"/>
              <Target Name="GetAssemblyAttributes"/>
              <Target Name="Build" DependsOnTargets="BeforeBuild;Scoped;CoreCompile;GetAssemblyAttributes"/>
            </Project>
            """);
    }

    private string Build()
    {
        using var process = Process.Start(new ProcessStartInfo(
            "dotnet", ["msbuild", "App.proj", "-nologo", "-nodeReuse:false", "-t:Build", "-getItem:AssemblyMetadata", "-getItem:AdditionalFiles", "-getItem:RuntimeHostConfigurationOption"])
        {
            WorkingDirectory = _app,
            RedirectStandardOutput = true,
        })!;
        var said = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, said);
        return said;
    }
}
