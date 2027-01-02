using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Rask.DevTools.Tests;

/// <summary>A publish without the devtools leaves out Rask.Ui when they alone brought it, and never when the app has it by another way.</summary>
/// <remarks>Restored, packed and published for real, with stand-ins for the kit and the devtools: what a restore writes down is what the targets go by.</remarks>
public sealed class PublishKeepsTheKitTests : IDisposable
{
    private const string ByPackage = """<PackageReference Include="Shop.Parts" Version="1.0.0"/>""";
    private const string ByProject = """<ProjectReference Include="../Shop.Parts/Shop.Parts.csproj"/>""";

    private readonly string _root = Directory.CreateTempSubdirectory("rask-devtools-publish-").FullName;

    [Theory]
    [InlineData(ByPackage, true)]
    [InlineData(ByProject, true)]
    [InlineData("", false)]
    public void The_kit_goes_only_when_the_devtools_alone_brought_it(string library, bool stays)
    {
        // A folder of its own for the packages: the machine's must not learn a Rask.Ui that is none.
        Write("nuget.config", """
            <configuration>
              <config><add key="globalPackagesFolder" value="packages"/></config>
              <packageSources><clear/><add key="feed" value="feed"/></packageSources>
            </configuration>
            """);
        Directory.CreateDirectory(Path.Combine(_root, "feed"));
        Project("Rask.Ui", "", "public class Kit;");
        // The library keeps the kit from the compiler of the app that uses it.
        Project("Shop.Parts", """<ProjectReference Include="../Rask.Ui/Rask.Ui.csproj" PrivateAssets="compile"/>""", "public class Parts : Kit;");
        Project("Rask.DevTools", """<ProjectReference Include="../Rask.Ui/Rask.Ui.csproj" PrivateAssets="all"/>""", "public class Panel : Kit;");
        Project("Shop", $"""<ProjectReference Include="../Rask.DevTools/Rask.DevTools.csproj"/>{library}""", "public class Shop;",
            $"""<Import Project="{Path.Combine(Source(), "Rask.DevTools", "buildTransitive", "Rask.DevTools.targets")}"/>""");
        Run("pack", "Rask.Ui", "-o", "feed");
        Run("pack", "Shop.Parts", "-o", "feed");

        Run("publish", "Shop", "-o", "out", "-p:RaskDevTools=false");

        string[] expected = [.. stays ? ["Rask.Ui.dll"] : Array.Empty<string>(), .. library.Length > 0 ? ["Shop.Parts.dll"] : Array.Empty<string>(), "Shop.dll"];
        Assert.Equal(expected, Directory.GetFiles(Path.Combine(_root, "out"), "*.dll").Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Source([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../src"));

    private void Write(string file, string text)
    {
        var path = Path.Combine(_root, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private void Project(string name, string references, string code, string import = "")
    {
        Write($"{name}/{name}.cs", code);
        Write($"{name}/{name}.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net11.0</TargetFramework><Version>1.0.0</Version></PropertyGroup>
              <ItemGroup>{references}</ItemGroup>
              {import}
            </Project>
            """);
    }

    private void Run(string verb, string project, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("dotnet", [verb, project, "-nologo", "-nodeReuse:false", "-v:q", "-c", "Release", .. arguments])
        {
            WorkingDirectory = _root,
            RedirectStandardOutput = true,
        })!;
        var said = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, said);
    }
}
