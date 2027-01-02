using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace UiTests;

/// <summary>What the build tells the running app is in its assembly, whoever writes the assembly info.</summary>
public sealed class MetadataDeliveryTests : IDisposable
{
    private readonly string _app = Directory.CreateTempSubdirectory("rask-metadata-").FullName;

    [Theory]
    [InlineData("")]
    [InlineData("<GenerateAssemblyInfo>false</GenerateAssemblyInfo>")]
    [InlineData("<GenerateAssemblyMetadataAttributes>false</GenerateAssemblyMetadataAttributes>")]
    public void An_app_is_told_of_its_kit_and_its_stylesheet_once_whoever_writes_its_assembly_info(string property)
    {
        Write(property);

        Build();
        Build(); // the kit's sheets, written by the first, are files the second sees: it compiles once more, whoever writes the info
        var before = File.GetLastWriteTimeUtc(Assembly());
        Build();

        Assert.Equal(
            [("Rask.SpaDistDir", """/app "one"/dist"""), ("Rask.Stylesheet", "css/app.css"), ("Rask.Ui.Stylesheet", "compiled-in"), ("RaskSite:Shop", "/src/Shop")],
            Told());
        Assert.Equal(before, File.GetLastWriteTimeUtc(Assembly())); // nothing changed, so nothing is compiled again
    }

    public void Dispose() => Directory.Delete(_app, recursive: true);

    private static string Source([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../src"));

    private string Assembly() => Path.Combine(_app, "obj", "Debug", "net11.0", "App.dll");

    private List<(string, string)> Told() =>
        [.. System.Reflection.Assembly.Load(File.ReadAllBytes(Assembly())).GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(told => told.Key.StartsWith("Rask", StringComparison.Ordinal))
            .Select(told => (told.Key, told.Value!)).Order()];

    private void Write(string property)
    {
        Directory.CreateDirectory(Path.Combine(_app, "Styles"));
        File.WriteAllText(Path.Combine(_app, "Styles", "app.css"), "@import \"./vendor/rask-ui/nova.css\";");
        File.WriteAllText(Path.Combine(_app, "App.cs"), "public static class App;");
        File.WriteAllText(Path.Combine(_app, "App.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <RaskTailwindInput>Styles/app.css</RaskTailwindInput>
                {property}
              </PropertyGroup>
              <ItemGroup>
                <AssemblyMetadata Include="Rask.Stylesheet" Value="css/app.css"/>
                <AssemblyMetadata Include="Rask.SpaDistDir" Value="/app &quot;one&quot;/dist"/>
              </ItemGroup>
              <Import Project="{Path.Combine(Source(), "Rask.Core", "build", "Rask.Core.targets")}"/>
              <Import Project="{Path.Combine(Source(), "Rask.Ui", "build", "Rask.Ui.targets")}"/>
              <Target Name="WrittenAtOnce" BeforeTargets="GetAssemblyAttributes">
                <ItemGroup>
                  <AssemblyAttribute Include="System.Reflection.AssemblyMetadataAttribute"><_Parameter1>RaskSite:Shop</_Parameter1><_Parameter2>/src/Shop</_Parameter2></AssemblyAttribute>
                </ItemGroup>
              </Target>
            </Project>
            """);
    }

    private void Build()
    {
        using var process = Process.Start(new ProcessStartInfo("dotnet", ["build", "App.csproj", "-nologo", "-nodeReuse:false", "-v:q"])
        {
            WorkingDirectory = _app,
            RedirectStandardOutput = true,
        })!;
        var said = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, said);
    }
}
