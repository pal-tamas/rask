using Rask.TestFiles;

namespace Rask.Wasm.Tests.Build;

/// <summary>
///     Prerendering compiles the app's own sources a second time, for <c>net11.0</c>, out of a companion
///     project generated into <c>obj/</c>. These assert what it wrote.
/// </summary>
/// <remarks>
///     Only the generation step, deliberately — the same trade as
///     <c>BrowserCompanionGenerationTests</c>: actually publishing a prerendered app takes minutes and
///     does not belong in the unit gate, and generation is where the failures are, because the file is
///     assembled out of MSBuild items rather than written by hand.
///     <para>
///         The failure that prompted these: the companion carried the app's references but not its
///         global usings, so an app declaring <c>&lt;Using Include="..."/&gt;</c> in its csproj could not
///         prerender. It surfaces as CS0103 on a name whose assembly IS on the companion's reference
///         list, which reads as the app being broken rather than as a missing using — and it is invisible
///         until someone turns prerendering on.
///     </para>
///     <para>
///         Embedded resources were the same omission again, and quieter still: they cost no compile
///         error at all. The companion built, ran, and threw at RENDER time on every page that reads a
///         resource — which the pass catches and reports as a skip, so the only symptom is a smaller
///         sitemap. Sixteen of this repo's own twenty routes were skipped that way, with a green publish.
///     </para>
/// </remarks>
public class PrerenderCompanionGenerationTests : IDisposable
{
    private readonly string _dir;

    public PrerenderCompanionGenerationTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "rask-prerender-companion-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "App.cs"), "namespace Fixture; public sealed class App { }");
        Directory.CreateDirectory(Path.Combine(_dir, "Features"));
        File.WriteAllText(Path.Combine(_dir, "Features", "Demo.cs"), "// read back at render time");
        File.WriteAllText(Path.Combine(_dir, "Features", "Notes.txt"), "no LogicalName of its own");
        File.WriteAllText(Path.Combine(_dir, "Features", "Demo.css"), ".demo { color: red; }");
        File.WriteAllText(Path.Combine(_dir, "Features", "Other.json"), "{}");
        File.WriteAllText(Path.Combine(_dir, "App.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <RootNamespace>Fixture</RootNamespace>
                <RaskPrerender>true</RaskPrerender>
              </PropertyGroup>
              <ItemGroup>
                <Using Include="Fixture.Widgets"/>
                <Using Include="Fixture.Helpers" Static="true"/>
                <Using Include="System.Collections.Generic" Alias="Coll"/>
              </ItemGroup>
              <ItemGroup>
                <EmbeddedResource Include="Features/Demo.cs">
                  <LogicalName>raksrc/Demo.cs</LogicalName>
                </EmbeddedResource>
                <EmbeddedResource Include="Features/Notes.txt"/>
              </ItemGroup>
              <ItemGroup>
                <AdditionalFiles Include="Features/Demo.css"/>
                <AdditionalFiles Include="Features/Other.json"/>
              </ItemGroup>
              <Target Name="AnnounceTheStylesheet" BeforeTargets="GetAssemblyAttributes">
                <ItemGroup>
                  <AssemblyMetadata Include="Rask.Stylesheet" Value="css/app.css"/>
                  <AssemblyMetadata Include="Rask.Old.Stylesheet" Value="compiled-in"/>
                  <AssemblyMetadata Include="Fixture.Odd" Value="{OddValueInProject}"/>
                </ItemGroup>
              </Target>
              <Import Project="{Path.Combine(SrcDir, "Rask.Wasm", "build", "Rask.Wasm.Prerender.targets")}"/>
            </Project>
            """);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { /* left behind on a locked file */ }
    }

    [Fact]
    public async Task The_apps_own_global_usings_reach_the_companion()
    {
        // The bug this file was added for. The companion compiles the app's SOURCES, so a source leaning
        // on a global using the csproj declares does not compile without it — and the resulting CS0103
        // points at the source, not at the missing using.
        var project = await Generate();

        Assert.Contains("<Using Include=\"Fixture.Widgets\" />", project, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_static_using_stays_static()
    {
        // Carrying the item but dropping the metadata is worse than dropping the item: `using X` and
        // `using static X` are different usings, so the companion would compile a subtly different
        // program and fail somewhere that says nothing about this.
        Assert.Contains(
            "<Using Include=\"Fixture.Helpers\" Static=\"true\" />", await Generate(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_aliased_using_keeps_its_alias()
    {
        Assert.Contains(
            "<Using Include=\"System.Collections.Generic\" Alias=\"Coll\" />",
            await Generate(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_using_is_emitted_exactly_once()
    {
        // Three emission lines partition the set by metadata. Getting the conditions wrong the other way
        // duplicates an item rather than dropping it, which is a build error in the companion — but one
        // that names the generated file, not the app, so it is worth pinning here instead.
        var project = await Generate();

        Assert.Equal(1, Occurrences(project, "Include=\"Fixture.Widgets\""));
        Assert.Equal(1, Occurrences(project, "Include=\"Fixture.Helpers\""));
        Assert.Equal(1, Occurrences(project, "Include=\"System.Collections.Generic\""));
    }

    [Fact]
    public async Task An_embedded_resource_keeps_its_logical_name()
    {
        // A resource is found by NAME at runtime. The companion is a different assembly in a different
        // directory, so re-globbing the file is not enough — the name has to travel with it, or the
        // lookup fails with "not found in any registered assembly" on a file that is plainly embedded.
        var project = await Generate();

        Assert.Contains("<EmbeddedResource Include=\"", project, StringComparison.Ordinal);
        Assert.Contains("LogicalName=\"raksrc/Demo.cs\"", project, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_resource_with_no_logical_name_is_linked_back_to_the_apps_layout()
    {
        // Without a LogicalName the SDK computes the manifest name from RootNamespace plus the path
        // RELATIVE TO THE PROJECT — and the companion's project directory is the app's obj/, so the
        // computed name would differ. Link pins it back to where the app has the file.
        Assert.Contains("Link=\"Features/Notes.txt\"", (await Generate()).Replace('\\', '/'), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_public_API_gate_does_not_cover_the_companion()
    {
        // The gate in Directory.Build.targets covers every project under src/, and the companion is
        // GENERATED into the app's obj/ — which is under src/. It can never carry a baseline, because
        // nothing tracks a file the build rewrites, and the app's own opt-out does not reach a project
        // generated from it. Missing, the gate failed the publish with "no baseline for net11.0" and
        // took the entire browser E2E gate down before one test ran. It only shows on a clean obj/,
        // so a warm one hides it — which is exactly why it is pinned here and not left to the gate.
        Assert.Contains(
            "<RaskPublicApiTracked>false</RaskPublicApiTracked>",
            await Generate(),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_SDKs_own_resource_glob_is_off()
    {
        // The companion's project directory sits inside the app's obj/. Left on, the SDK's default
        // EmbeddedResource glob would sweep up whatever a previous build left there and embed it.
        Assert.Contains(
            "<EnableDefaultEmbeddedResourceItems>false</EnableDefaultEmbeddedResourceItems>",
            await Generate(),
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("net11.0-browser", "net11.0")]
    [InlineData("net12.0-browser", "net12.0")]
    public async Task The_companion_is_the_apps_desktop_twin(string app, string companion)
    {
        // The companion carries the app's own package references, so it must restore the same .NET
        // version of every one of them the app was compiled against. It was a literal net10.0, which
        // rendered a net11.0-browser app with a different build of each dependency than it ships.
        var csproj = Path.Combine(_dir, "App.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace(
            "<TargetFramework>net11.0</TargetFramework>",
            $"<TargetFramework>{app}</TargetFramework>",
            StringComparison.Ordinal));

        Assert.Contains($"<TargetFramework>{companion}</TargetFramework>", await Generate(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_apps_scoped_stylesheets_reach_the_companion()
    {
        // The prerender renders through the scoped-asset registry, and the generator fills it only from the
        // .css AdditionalFiles it is handed. Missing, every page published with no data-r-* attributes and no
        // bundle <link>, and its scoped chrome painted unstyled until the runtime took over — a reflow on
        // every refresh. Carried as the app resolved them, and only the stylesheets: the app's other
        // AdditionalFiles are not the companion's business here.
        var project = (await Generate()).Replace('\\', '/');

        Assert.Equal(1, Occurrences(project, "Features/Demo.css\" />"));
        Assert.DoesNotContain("Other.json", project, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_companions_own_scoped_globs_are_off_and_TypeScript_is_rooted_at_the_app()
    {
        // Rask.Core.targets globs scoped .css and .ts from the COMPANION's directory, inside obj/, where no
        // component lives. Off, and the TypeScript named from the app instead — rooted there, because tsgo's
        // output tree and the AdditionalFiles transform both follow %(RecursiveDir) from that root.
        var project = (await Generate()).Replace('\\', '/');
        // Matched on the app directory's NAME: MSBuild spells a temp path through its resolved form (/private/var
        // on macOS), so the absolute prefix is not the one this test created it under.
        var app = "[^\"<]*/" + System.Text.RegularExpressions.Regex.Escape(Path.GetFileName(_dir));

        Assert.Contains("<RaskScopedCssAutoInclude>false</RaskScopedCssAutoInclude>", project, StringComparison.Ordinal);
        Assert.Contains("<RaskScopedTsGlob>false</RaskScopedTsGlob>", project, StringComparison.Ordinal);
        Assert.Matches($"<RaskScopedTsRootDir>{app}</RaskScopedTsRootDir>", project);
        Assert.Matches($"<_RaskScopedTs Include=\"{app}/\\*\\*/\\*\\.ts\" Exclude=\"{app}/bin/\\*\\*;", project);
        Assert.Contains("/**/*.d.ts\" />", project, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_app_that_opts_out_of_scoped_TypeScript_gets_none_in_the_companion()
    {
        var csproj = Path.Combine(_dir, "App.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace(
            "<RaskPrerender>true</RaskPrerender>",
            "<RaskPrerender>true</RaskPrerender><RaskScopedTsAutoInclude>false</RaskScopedTsAutoInclude>",
            StringComparison.Ordinal));

        Assert.DoesNotContain("<_RaskScopedTs Include=", await Generate(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_apps_assembly_metadata_reaches_the_companion()
    {
        // The host decides what the document links from the App's ASSEMBLY: Rask.Tailwind announces where
        // the app's sheet is served, and Rask.Old that the kit is compiled into it — both from targets that
        // look at the app's Styles/app.css and hook GetAssemblyAttributes, as the fixture's does. The
        // companion has no such file, so its assembly said neither, and every baked page of an app with
        // ONE stylesheet still linked the kit's precompiled /css/rask-ui.css, which that app does not
        // ship: a 404 on first paint, in the published site, with the booted app linking correctly.
        var project = await Generate();

        Assert.Equal(1, Occurrences(project, "<AssemblyMetadata Include=\"Rask.Old.Stylesheet\" Value=\"compiled-in\" />"));
        Assert.Equal(1, Occurrences(project, "<AssemblyMetadata Include=\"Rask.Stylesheet\" Value=\"css/app.css\" />"));
    }

    [Fact]
    public async Task An_app_shipped_without_culture_data_is_prerendered_without_it()
    {
        // An English-only app ships no ICU, so the browser formats "en" with the invariant culture's data
        // (03/14/2026). The build machine has real en-US data (3/14/2026), and a companion that used it baked
        // a page the booted app then contradicted. The companion runs under the browser's globalization.
        var csproj = Path.Combine(_dir, "App.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace(
            "<RaskPrerender>true</RaskPrerender>",
            "<RaskPrerender>true</RaskPrerender><InvariantGlobalization>true</InvariantGlobalization>",
            StringComparison.Ordinal));

        Assert.Contains("<InvariantGlobalization>true</InvariantGlobalization>", await Generate(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_app_shipping_culture_data_is_prerendered_with_it()
    {
        var csproj = Path.Combine(_dir, "App.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace(
            "<RaskPrerender>true</RaskPrerender>",
            "<RaskPrerender>true</RaskPrerender><InvariantGlobalization>false</InvariantGlobalization><PredefinedCulturesOnly>false</PredefinedCulturesOnly>",
            StringComparison.Ordinal));

        var project = await Generate();

        Assert.DoesNotContain("<InvariantGlobalization>true", project, StringComparison.Ordinal);
        Assert.Contains("<PredefinedCulturesOnly>false</PredefinedCulturesOnly>", project, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_apps_own_version_reaches_the_companion()
    {
        // An app that shows its version reads it off its assembly. The companion is another assembly, and one
        // without a version of its own is 1.0.0: the page said that until the booted app corrected it.
        var csproj = Path.Combine(_dir, "App.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace(
            "<RaskPrerender>true</RaskPrerender>",
            "<RaskPrerender>true</RaskPrerender><Version>2.3.0-beta.1</Version><AssemblyVersion>2.0.0.0</AssemblyVersion>",
            StringComparison.Ordinal));

        var project = await Generate();

        Assert.Contains("<Version>2.3.0-beta.1</Version>", project, StringComparison.Ordinal);
        Assert.Contains("<AssemblyVersion>2.0.0.0</AssemblyVersion>", project, StringComparison.Ordinal);
        Assert.Contains("<InformationalVersion>2.3.0-beta.1</InformationalVersion>", project, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_commit_in_the_version_is_left_to_the_companions_own_build()
    {
        // By the time the companion is written the SDK has put the commit behind the version. Carried along, the
        // companion's build would put it there a second time.
        var csproj = Path.Combine(_dir, "App.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace(
            "<RaskPrerender>true</RaskPrerender>",
            "<RaskPrerender>true</RaskPrerender><InformationalVersion>2.3.0+build.7</InformationalVersion><SourceRevisionId>0a1b2c3</SourceRevisionId>",
            StringComparison.Ordinal));

        var project = await Generate();

        Assert.Contains("<InformationalVersion>2.3.0+build.7</InformationalVersion>", project, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_app_that_calls_JavaScript_with_JSImport_is_prerendered()
    {
        // The attribute writes unsafe code, which the app's project allows: the companion did not, and failed with CS0227.
        var csproj = Path.Combine(_dir, "App.csproj");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace(
            "<RaskPrerender>true</RaskPrerender>", "<RaskPrerender>true</RaskPrerender><AllowUnsafeBlocks>true</AllowUnsafeBlocks>", StringComparison.Ordinal));

        Assert.Contains("<AllowUnsafeBlocks>true</AllowUnsafeBlocks>", await Generate(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Each_resource_is_emitted_exactly_once()
    {
        // Two emission lines partition the set on whether the item names itself. A condition wrong the
        // other way emits both twice, which the companion then fails to build on — naming the generated
        // file rather than the app.
        var project = await Generate();

        Assert.Equal(1, Occurrences(project, "Demo.cs\" LogicalName="));
        Assert.Equal(1, Occurrences(project.Replace('\\', '/'), "Link=\"Features/Notes.txt\""));
    }

    [Fact]
    public async Task A_metadata_value_reaches_the_companion_as_the_app_set_it()
    {
        // Written into an XML attribute that MSBuild then reads: a quote or a '<' unescaped would end the attribute
        // or the element and leave a project that does not load, and a ';' or '$(' would read back as a list or
        // a property rather than the value.
        var project = await Generate();

        var line = project.Split('\n').Single(l => l.Contains("\"Fixture.Odd\"", StringComparison.Ordinal));
        var written = System.Xml.Linq.XElement.Parse(line.Trim()).Attribute("Value")!.Value;
        Assert.Equal(OddValue, Uri.UnescapeDataString(written));
    }

    // What the app means, and the same value as its csproj has to spell it.
    private const string OddValue = "a \"b\" <c> & d; e $(X) 50% @x";
    private const string OddValueInProject = "a &quot;b&quot; &lt;c&gt; &amp; d%3B e %24(X) 50%25 %40x";

    private static int Occurrences(string haystack, string needle)
    {
        var count = 0;
        for (var i = haystack.IndexOf(needle, StringComparison.Ordinal);
             i >= 0;
             i = haystack.IndexOf(needle, i + needle.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private async Task<string> Generate()
    {
        var result = await TestProcess.Run(
            "dotnet",
            ["msbuild", "App.csproj", "-t:RaskGeneratePrerenderCompanion", "-nologo", "-v:quiet", "-nodeReuse:false"],
            _dir,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.ExitCode == 0, $"generation failed:\n{result.StandardOutput}\n{result.StandardError}");

        var generated = Path.Combine(_dir, "obj", "rask-prerender", "App.Prerender.csproj");
        Assert.True(File.Exists(generated), $"no companion was generated:\n{result.StandardOutput}");
        return File.ReadAllText(generated);
    }

    private static string SrcDir
    {
        get
        {
            var dir = AppContext.BaseDirectory;
            while (dir is not null && !Directory.Exists(Path.Combine(dir, "src", "Rask.Wasm")))
            {
                dir = Path.GetDirectoryName(dir);
            }

            Assert.NotNull(dir);
            return Path.Combine(dir!, "src");
        }
    }
}
