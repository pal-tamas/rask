using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Rask.Cli.Tests;

/// <summary>
///     Structural contract for the build integration that every <c>rask new</c> app depends on.
///     <para>
///         <b>Why this lives here, and why it is structural.</b> <c>src/Rask.Core/build/Rask.Core.targets</c>
///         is the only thing that registers scoped <c>.css</c>/<c>.js</c> siblings as
///         <c>@(AdditionalFiles)</c> — and both scoped-asset generators read <i>only</i>
///         <c>AdditionalTextsProvider</c>. For a year it reached no NuGet consumer at all: Rask.Core is
///         <c>IsPackable=false</c>, so its own <c>Pack="true"</c> item was inert, and the host packages
///         packed only their own <c>build/</c> folder. Scoped CSS and JS silently did nothing in every
///         scaffolded app, and RASK015/RASK017 could never fire (#544).
///     </para>
///     <para>
///         Nothing caught it because every in-repo project imports the file directly via
///         <c>Directory.Build.targets</c>, so samples, tests and E2E are all immune — the defect existed
///         only on the far side of a <c>dotnet pack</c>. These assertions are cheap and run in the
///         <i>default</i> gate, which is the point: the behavioural proof lives in
///         <see cref="ProjectGeneratorBuildE2ETests" /> behind <c>RASK_CLI_BUILD_E2E=1</c>, and a guard
///         that only runs opt-in is a guard that runs approximately never.
///     </para>
///     <para>
///         <b>Honest limitation.</b> This <i>models</i> two NuGet rules rather than observing them —
///         that <c>PackagePath="build\"</c> lands at <c>build/</c>, and that <c>build/&lt;PackageId&gt;</c>
///         is the only file NuGet auto-imports. Both are stable and documented; the build-E2E observes
///         them for real by compiling a scaffolded app against a packed feed.
///     </para>
/// </summary>
public sealed partial class PackagingContractTests
{
    private static readonly string _repoRoot = CliBuildE2E.FindRepoRoot();

    /// <summary>The packages that ship the generators, and so must also ship what feeds them.</summary>
    public static TheoryData<string> HostPackages() => new() { "Rask.Server", "Rask.Wasm" };

    [Fact]
    public void Every_generator_assembly_is_packed_by_someone()
    {
        // A generator that no package ships reaches no consumer. The in-repo build hides this
        // completely: every project and test that wants one names it as an explicit
        // OutputItemType="Analyzer" ProjectReference, and analyzers do NOT flow through a
        // ProjectReference — so the generator runs everywhere in this repo and nowhere outside it.
        //
        // Rask.Api shipped exactly that: hosting with no typed client, green across the whole solution,
        // caught only by a browser-rung publish that restored the real package 95 seconds in.
        //
        // Deliberately NOT "a project referencing an analyzer must pack it" — 17 projects reference one
        // without packing it, correctly, because they receive it transitively through a package
        // dependency or through RaskAnalyzerPack.targets. The invariant is about the generator, not
        // about its consumers.
        var packed = new List<string>();

        foreach (var file in RepoFiles.EnumerateSourceFiles(Path.Combine(_repoRoot, "src"))
                     .Where(f => f.EndsWith(".csproj", StringComparison.Ordinal)
                         || f.EndsWith(".targets", StringComparison.Ordinal)))
        {
            var doc = TryLoad(file);

            if (doc is null)
            {
                continue;
            }

            packed.AddRange(doc.Descendants("None")
                .Where(n => n.Attribute("PackagePath")?.Value.Replace('\\', '/')
                    .StartsWith("analyzers/", StringComparison.OrdinalIgnoreCase) == true)
                .Select(n => n.Attribute("Include")?.Value ?? string.Empty));
        }

        var orphans = SourceProjects()
            .Where(p => p.Key.EndsWith(".Generators", StringComparison.Ordinal)
                || p.Key.EndsWith(".CodeFixes", StringComparison.Ordinal))
            .Where(p => !packed.Any(include =>
                include.Replace('\\', '/').EndsWith("/" + p.Key + ".dll", StringComparison.Ordinal)))
            .Select(p => p.Key)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            orphans.Count == 0,
            "These generator assemblies are packed by no package, so a consumer restoring from NuGet "
            + "gets the runtime with none of the code generation — invisible in-repo, because a "
            + "ProjectReference hands the analyzer over and a package dependency is the only thing that "
            + "does so for real consumers:\n  " + string.Join("\n  ", orphans));
    }

    [Fact]
    public void Every_file_a_project_packs_by_name_exists()
    {
        // NU5019 is a PACK-time error, so a csproj naming a file it does not have builds, tests and
        // runs perfectly — and then fails the one gate that packs, minutes into a publish, with a path
        // rather than an explanation. Rask.Api.Client shipped exactly that: the readme-pack block was
        // copied in and the NUGET.md was never written.
        //
        // Only literal Includes are checked. A glob that matches nothing is a different (and quieter)
        // failure, already guarded for the analyzer payload by the _RaskVerify…Packed targets.
        //
        // A file absent from disk is NOT on its own a defect: four packages name an MSBuild task
        // assembly that no glob may match (#852 — a Pack glob is expanded at project EVALUATION, so on a
        // tree where the DLL is not yet built it silently packs nothing), and that DLL is dropped into
        // the source tree by a build-order-only ProjectReference. It therefore exists only after the
        // producing project has been built, and `dotnet test tests/Rask.Cli.Tests` alone never builds it.
        //
        // Reporting that as "`dotnet pack` fails NU5019" named a real project and a real file and read
        // as "the meta package is broken", when the actual cause was building one project instead of the
        // solution (#1006). So the two cases are now separated by the only thing that distinguishes them:
        // whether anything in the project PRODUCES the file. `Foo.Tasks.dll` alongside a ProjectReference
        // to `Foo.Tasks.csproj` is an unbuilt tree; anything else is the NU5019 trap this test exists for.
        //
        // The project's own bundle step is the second producer (#1163): Rask.Wasm packs gitignored
        // JavaScript that esbuild writes from TypeScript during its build.
        var offenders = new SortedSet<string>(StringComparer.Ordinal);
        var unbuilt = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var (name, path) in SourceProjects())
        {
            var directory = Path.GetDirectoryName(path)!;
            var project = XDocument.Load(path);

            var produced = project.Descendants("ProjectReference")
                .Select(r => r.Attribute("Include")?.Value)
                .Where(i => i is not null)
                .Select(i => Path.GetFileNameWithoutExtension(i!.Replace('\\', '/')))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var bundled = BundleOutputs(project);

            // MSBuild reads `Include="a;b"` as two items, so each path is checked on its own.
            var packed = project.Descendants("None")
                .Where(none => none.Attribute("Pack")?.Value.Equals("true", StringComparison.OrdinalIgnoreCase) == true)
                .SelectMany(none => (none.Attribute("Include")?.Value ?? "")
                    .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .SelectMany(include => Transformed(project, directory, include));

            foreach (var include in packed)
            {
                if (include.Contains('*', StringComparison.Ordinal) ||
                    include.Contains('$', StringComparison.Ordinal))
                {
                    continue;
                }

                if (File.Exists(Path.Combine(directory, include.Replace('\\', Path.DirectorySeparatorChar))))
                {
                    continue;
                }

                var assembly = Path.GetFileName(include.Replace('\\', '/'));

                if (assembly.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
                    produced.Contains(Path.GetFileNameWithoutExtension(assembly)))
                {
                    unbuilt.Add($"{name} packs '{include}', produced by its ProjectReference to "
                        + $"{Path.GetFileNameWithoutExtension(assembly)}");
                }
                else if (bundled.Contains(include.Replace('\\', '/')) || bundled.Contains(Path.GetDirectoryName(include.Replace('\\', '/')) + "/"))
                {
                    unbuilt.Add($"{name} packs '{include}', written by its own bundle step");
                }
                else
                {
                    offenders.Add($"{name} packs '{include}', which does not exist and nothing produces");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            "These projects name a file to pack that is not on disk and that neither a ProjectReference "
            + "nor a bundle step produces, so `dotnet pack` fails NU5019 — invisible to build and test:\n  "
            + string.Join("\n  ", offenders)
            + (unbuilt.Count == 0
                ? string.Empty
                : "\n\nSeparately, and NOT a defect: these are produced by a build that has not run "
                    + "here yet (`dotnet build Rask.slnx`):\n  " + string.Join("\n  ", unbuilt)));
    }

    [Fact]
    public void A_file_the_projects_own_bundle_step_writes_is_not_reported_as_missing()
    {
        var project = XDocument.Parse("""
            <Project>
              <Target Name="_Bundle">
                <Exec Command="&quot;$(Esbuild)&quot; &quot;$(MSBuildProjectDirectory)/Resources/app.ts&quot; --bundle --outfile=&quot;$(MSBuildProjectDirectory)/Browser/app.js&quot; $(Minify)" />
              </Target>
            </Project>
            """);

        var outputs = BundleOutputs(project);

        Assert.Equal(["Browser/app.js"], outputs);
    }

    // A folder of scripts is packed as `@(Source->'Browser\folder\%(Filename).js')`: one file for each source the project,
    // or a props file it imports, names. A glob over the output would be expanded before the build has written it.
    [Fact]
    public void A_file_packed_for_each_source_of_a_folder_is_checked_one_by_one()
    {
        var directory = Path.Combine(_repoRoot, "src", "Rask.Wasm");
        var project = XDocument.Load(Path.Combine(directory, "Rask.Wasm.csproj"));

        var packed = Transformed(project, directory, @"@(RaskHookTs->'Browser\rask-hooks\%(Filename).js')").ToList();

        Assert.Contains(@"Browser\rask-hooks\calendar.js", packed);
        Assert.Contains(@"Browser\rask-hooks\rtc.js", packed);
        Assert.Contains("Browser/rask-hooks/", BundleOutputs(project));
        Assert.Throws<InvalidOperationException>(() => Transformed(project, directory, @"@(Nothing->'Browser\%(Filename).js')").ToList());
    }

    [Fact]
    public void The_local_feed_carries_what_its_own_packages_depend_on()
    {
        // A packable ProjectReference becomes a real <dependency> in the nuspec, so a package in the
        // feed whose dependency is NOT in the feed fails to restore with NU1101 — and takes every
        // scaffolded build down with it, not just the feature that added the reference.
        //
        // That is worth catching in a second rather than in the build gate. Adding Rask.Wire as a
        // dependency of the old Rask.Cqrs package broke every ProjectGeneratorBuildE2E, TutorialChapterBuildE2E and
        // SpaTailwindBuildE2E case at once, and only showed up on the far side of an opt-in gate that
        // packs the feed, queues for a machine-wide lane and then builds real projects. This assertion
        // reads the same list and answers the same question with no packing at all.
        // Keyed by PACKAGE id, which is what the feed and a nuspec name: Rask.Core ships as `Rask`.
        var projects = SourceProjects().ToDictionary(p => PackageIdOf(p.Value), p => p.Value, StringComparer.Ordinal);
        var feed = CliBuildE2E.FeedPackages.ToHashSet(StringComparer.Ordinal);
        var missing = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var package in CliBuildE2E.FeedPackages)
        {
            if (!projects.TryGetValue(package, out var path))
            {
                continue;
            }

            foreach (var reference in XDocument.Load(path).Descendants("ProjectReference"))
            {
                var include = reference.Attribute("Include")?.Value;

                if (include is null)
                {
                    continue;
                }

                var referenced = Path.Combine(Path.GetDirectoryName(path)!, include.Replace('\\', Path.DirectorySeparatorChar));
                var target = File.Exists(referenced)
                    ? PackageIdOf(referenced)
                    : Path.GetFileNameWithoutExtension(include.Replace('\\', '/'));

                // A reference that contributes no nuspec dependency cannot break a restore: analyzers
                // (ReferenceOutputAssembly="false") and PrivateAssets="all" are both invisible to
                // consumers, and an unpackable target is already covered by PackageDependencyTests.
                if (reference.Attribute("ReferenceOutputAssembly")?.Value
                        .Equals("false", StringComparison.OrdinalIgnoreCase) == true ||
                    reference.Attribute("PrivateAssets")?.Value
                        .Equals("all", StringComparison.OrdinalIgnoreCase) == true ||
                    reference.Element("PrivateAssets")?.Value
                        .Equals("all", StringComparison.OrdinalIgnoreCase) == true)
                {
                    continue;
                }

                if (projects.TryGetValue(target, out var targetPath) &&
                    IsPackableProject(targetPath) &&
                    !feed.Contains(target))
                {
                    missing.Add($"{target} (depended on by {package})");
                }
            }
        }

        Assert.True(
            missing.Count == 0,
            "These packages are dependencies of something in CliBuildE2E.FeedPackages but are not in the "
            + "feed themselves, so every scaffolded build restoring against it fails NU1101. Add them to "
            + "FeedPackages:\n  " + string.Join("\n  ", missing));
    }

    [Theory]
    [InlineData("Rask.Server")]
    [InlineData("Rask.Wasm")]
    public void A_host_hands_no_component_kit_to_the_app_it_hosts(string host)
    {
        // A server app has the console through its host, and the console is drawn with Rask.Ui. Were the kit handed on to
        // compile against, `Ui` would be that kit's in every app, also in one that names another or none.
        var projects = SourceProjects();
        var seen = new HashSet<string>(StringComparer.Ordinal) { host };
        var left = new Queue<string>(seen);
        while (left.TryDequeue(out var project))
        {
            foreach (var reference in XDocument.Load(projects[project]).Descendants("ProjectReference"))
            {
                var name = Path.GetFileNameWithoutExtension((reference.Attribute("Include")?.Value ?? "").Replace('\\', '/'));
                var kept = (reference.Attribute("PrivateAssets") ?? (XObject?)reference.Element("PrivateAssets")) switch
                {
                    XAttribute attribute => attribute.Value,
                    XElement element => element.Value,
                    _ => "",
                };
                var handedOn = !kept.Split(';').Any(static asset => asset.Trim().ToLowerInvariant() is "all" or "compile");
                if (handedOn && !string.Equals(reference.Attribute("ReferenceOutputAssembly")?.Value, "false", StringComparison.OrdinalIgnoreCase)
                    && projects.ContainsKey(name) && seen.Add(name))
                {
                    left.Enqueue(name);
                }
            }
        }

        Assert.Contains("Rask.Core", seen); // the walk went somewhere
        Assert.DoesNotContain("Rask.Ui", seen);
        Assert.DoesNotContain("Rask.Old", seen);
    }

    [Fact]
    public void Every_hook_the_meta_package_brings_is_packed_transitively_too()
    {
        // NuGet imports build/ for a DIRECT PackageReference and buildTransitive/ for a package that arrives
        // through another one. A scaffolded app names only `Rask`, so every build hook its dependencies
        // ship — the scoped-asset globs, Tailwind, the kit's sheet, each battery's implicit using — reaches
        // it through buildTransitive/ or not at all. Rask.DevTools already packs both; this pins the rest.
        //
        // Structural, like the neighbours: in-repo nothing can see it, because Directory.Build.props/targets
        // import every hook straight off disk. Only a consumer restoring the real package can, and the
        // failure is silent — the app builds, and scoped CSS does nothing (#544, the same shape).
        var projects = SourceProjects();
        var offenders = new SortedSet<string>(StringComparer.Ordinal);

        // Every packable project: Rask.Server and Rask.Wasm each bring the core and a dozen batteries, so any
        // package's hook may be reached transitively.
        foreach (var (package, csproj) in projects.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!IsPackableProject(csproj))
            {
                continue;
            }

            // The project's own pack items, plus whatever a src/Rask*BuildPack.targets it imports packs for it.
            var doc = XDocument.Load(csproj);
            var files = new List<XDocument> { doc };
            files.AddRange(doc.Descendants("Import")
                .Select(i => i.Attribute("Project")?.Value ?? string.Empty)
                .Where(p => p.EndsWith("BuildPack.targets", StringComparison.Ordinal))
                .Select(p => XDocument.Load(Path.Combine(_repoRoot, "src", Path.GetFileName(p.Replace('\\', '/'))))));

            // One item may name several destinations (`a;b`), the way Rask.DevTools packs its targets.
            var packed = files.SelectMany(f => f.Descendants("None"))
                .Where(e => e.Attribute("Pack")?.Value == "true")
                .SelectMany(e => (e.Attribute("PackagePath")?.Value ?? string.Empty).Split(';')
                    .Select(path => (
                        Include: e.Attribute("Include")?.Value ?? string.Empty,
                        Exclude: e.Attribute("Exclude")?.Value ?? string.Empty,
                        Path: path.Replace('\\', '/'))))
                .ToList();

            // A project that keeps a buildTransitive/ folder of its own (Rask.Wire: the two props files differ on
            // purpose) has answered the question for every hook it packs.
            if (packed.Any(p => p.Include.StartsWith("buildTransitive\\", StringComparison.Ordinal)))
            {
                continue;
            }

            // The twin names its destination FILE (a folder path would land at buildTransitive//<file>, NU5129),
            // so only the folder is compared: the same Include, packed under buildTransitive/. Its Exclude may
            // be wider — a Razor-SDK project's twin leaves out the .props the SDK already ships a shim for.
            foreach (var item in packed.Where(p => p.Path.StartsWith("build/", StringComparison.Ordinal)))
            {
                if (!packed.Any(p => p.Include == item.Include
                                     && p.Path.StartsWith("buildTransitive/", StringComparison.Ordinal)))
                {
                    offenders.Add($"{package}: <None Include=\"{item.Include}\" … PackagePath=\"{item.Path}\"> has no buildTransitive twin");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            "These hooks reach a direct reference only. An app that reaches the package through Rask.Server or "
            + "Rask.Wasm never imports them, so the feature they carry silently does nothing there. Pack each one a "
            + "second time under buildTransitive\\:\n  " + string.Join("\n  ", offenders));
    }

    // The project-relative files a project's own esbuild steps write, read off each Exec's --outfile, and the folders they
    // fill, off its --outdir: those end with a slash.
    private static HashSet<string> BundleOutputs(XDocument project)
    {
        var outputs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var command in project.Descendants("Exec").Select(e => e.Attribute("Command")?.Value ?? ""))
        {
            foreach (Match written in BundleOutput().Matches(command))
            {
                outputs.Add(written.Groups["path"].Value + (written.Groups["kind"].Value is "dir" ? "/" : ""));
            }
        }

        return outputs;
    }

    // `@(Item->'folder\%(Filename).js')` as the files it names; anything else as it is.
    private static IEnumerable<string> Transformed(XDocument project, string directory, string include)
    {
        if (FileNameTransform().Match(include) is not { Success: true } transform)
        {
            return [include];
        }

        var item = transform.Groups["item"].Value;
        var files = Declaring(project, directory)
            .SelectMany(file => file.Project.Descendants(item)
                .SelectMany(found => found.Attribute("Include")!.Value.Replace("$(MSBuildThisFileDirectory)", "", StringComparison.Ordinal).Split(';'))
                .Select(glob => (file.Directory, Glob: glob)))
            .SelectMany(found => Directory.EnumerateFiles(Path.Combine(found.Directory, Path.GetDirectoryName(found.Glob.Replace('\\', '/'))!), Path.GetFileName(found.Glob.Replace('\\', '/'))))
            .Select(file => transform.Groups["before"].Value + Path.GetFileNameWithoutExtension(file) + transform.Groups["after"].Value)
            .ToList();
        return files.Count > 0 ? files : throw new InvalidOperationException($"{include} names no file: nothing declares {item}, or its folder is empty.");
    }

    // The project, and each file beside it or elsewhere in the tree that it imports by a path of its own.
    private static IEnumerable<(XDocument Project, string Directory)> Declaring(XDocument project, string directory) =>
        project.Descendants("Import")
            .Select(import => Path.GetFullPath(Path.Combine(directory, (import.Attribute("Project")?.Value ?? "").Replace('\\', '/'))))
            .Where(File.Exists)
            .Select(file => (XDocument.Load(file), Path.GetDirectoryName(file)!))
            .Prepend((project, directory));

    [GeneratedRegex("""--out(?<kind>file|dir)="\$\(MSBuildProjectDirectory\)/(?<path>[^"]+)["]""", RegexOptions.ExplicitCapture)]
    private static partial Regex BundleOutput();

    [GeneratedRegex("""^@\((?<item>\w+)->'(?<before>[^%']*)%\(Filename\)(?<after>[^%']*)'\)$""", RegexOptions.ExplicitCapture)]
    private static partial Regex FileNameTransform();

    private static Dictionary<string, string> SourceProjects() =>
        RepoFiles.EnumerateSourceFiles(Path.Combine(_repoRoot, "src")).Where(f => f.EndsWith(".csproj", StringComparison.Ordinal))
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path), path => path, StringComparer.Ordinal);

    // The id a project publishes under: its <PackageId>, or its file name when it declares none.
    private static string PackageIdOf(string csprojPath)
    {
        var declared = XDocument.Load(csprojPath).Descendants("PackageId").FirstOrDefault()?.Value.Trim();
        return string.IsNullOrEmpty(declared) || declared.Contains('$', StringComparison.Ordinal)
            ? Path.GetFileNameWithoutExtension(csprojPath)
            : declared;
    }

    private static bool IsPackableProject(string csprojPath) =>
        XDocument.Load(csprojPath).Descendants("IsPackable").LastOrDefault()?.Value
            .Equals("false", StringComparison.OrdinalIgnoreCase) != true;

    [Theory]
    [MemberData(nameof(HostPackages))]
    public void Each_host_package_has_the_entry_point_NuGet_will_auto_import(string package)
    {
        // NuGet auto-imports build/<PackageId>.{props,targets} and nothing else. A packed
        // build/Rask.Core.targets with no <PackageId>.targets to import it is dead bytes.
        var entry = Path.Combine(_repoRoot, "src", package, "build", $"{package}.targets");

        Assert.True(File.Exists(entry), $"{package} has no build/{package}.targets, so NuGet will never import its build integration.");
    }

    [Fact]
    public void The_core_package_s_entry_point_imports_its_build_integration()
    {
        // NuGet auto-imports build/<PackageId>.{props,targets} and nothing else. Rask.Core is the `Rask`
        // package, so build/Rask.targets is what pulls Rask.Core.targets in for a consumer.
        var entry = XDocument.Load(Path.Combine(_repoRoot, "src", "Rask.Core", "build", "Rask.targets"));

        Assert.Contains(
            entry.Descendants("Import"),
            e => (e.Attribute("Project")?.Value ?? string.Empty).EndsWith("Rask.Core.targets", StringComparison.Ordinal));
    }

    [Fact]
    public void The_core_package_packs_its_build_integration_for_direct_and_transitive_consumers()
    {
        // An app references Rask.Server or Rask.Wasm, never `Rask` itself, so the integration has to reach it
        // through buildTransitive/ — a build/ copy alone would be imported by nothing an app ever writes.
        var csproj = XDocument.Load(Path.Combine(_repoRoot, "src", "Rask.Core", "Rask.Core.csproj"));

        var packed = csproj.Descendants("None")
            .Where(e => e.Attribute("Pack")?.Value == "true"
                        && (e.Attribute("Include")?.Value ?? string.Empty).StartsWith("build\\", StringComparison.Ordinal))
            .Select(e => (e.Attribute("PackagePath")?.Value ?? string.Empty).Replace('\\', '/'))
            .ToList();

        Assert.Contains(packed, p => p.StartsWith("build/", StringComparison.Ordinal));
        Assert.Contains(packed, p => p.StartsWith("buildTransitive/", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Every MSBuild task assembly a packed <c>.targets</c> will try to load, paired with the package
    ///     that has to ship it.
    /// </summary>
    /// <remarks>
    ///     Derived from the <c>UsingTask</c> that loads it rather than hand-listed, so a package that
    ///     grows a task is covered the day it does. Hand-kept lists are how the neighbouring gates rotted
    ///     — <c>Rask.Tailwind</c> was absent from <c>CliBuildE2E.FeedPackages</c> from the day it shipped,
    ///     and it is one of the three packages this finds.
    /// </remarks>
    public static TheoryData<string, string> PackedTaskAssemblies()
    {
        const string here = "$(MSBuildThisFileDirectory)";
        var data = new TheoryData<string, string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var dir in Directory.EnumerateDirectories(Path.Combine(_repoRoot, "src"))
                     .OrderBy(path => path, StringComparer.Ordinal))
        {
            var package = Path.GetFileName(dir);
            var targets = Path.Combine(dir, "build", $"{package}.targets");

            if (!File.Exists(targets) || !File.Exists(Path.Combine(dir, $"{package}.csproj")))
            {
                continue;
            }

            foreach (var task in XDocument.Load(targets).Descendants("UsingTask"))
            {
                var assembly = task.Attribute("AssemblyFile")?.Value ?? string.Empty;

                if (assembly.StartsWith(here, StringComparison.Ordinal)
                    && assembly.EndsWith(".dll", StringComparison.Ordinal)
                    && seen.Add(package + "/" + assembly))
                {
                    data.Add(package, assembly[here.Length..]);
                }
            }
        }

        return data;
    }

    /// <summary>
    ///     A task assembly produced during the build is packed by NAME, never left to <c>build\**</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A glob is expanded at project <b>evaluation</b>, before any target runs — including the
    ///         build of the <c>ProjectReference</c> that produces the DLL. On a tree where it is not
    ///         already on disk the glob matches nothing, <c>dotnet pack</c> <b>succeeds</b>, and the
    ///         package ships with a <c>UsingTask</c> pointing at a file that is not in it. The consumer
    ///         fails with MSB4062; packing again on the same machine is correct, because the first build
    ///         left the DLL behind — so it reads as flakiness rather than as a fact about ordering
    ///         (<see href="https://github.com/pal-tamas/rask/issues/852" />).
    ///     </para>
    ///     <para>
    ///         A literal <c>Include</c> needs the file only when the item is copied, which is after the
    ///         reference has built. It also turns the failure loud: a genuinely missing file is NU5019
    ///         and a non-zero pack, verified by pointing one at a name nothing produces.
    ///     </para>
    ///     <para>
    ///         Structural, like the rest of this class, and for the same reason — the defect exists only
    ///         on the far side of a <c>dotnet pack</c>, and only on a tree that has not built yet, which
    ///         no in-repo build ever is by the time a suite runs.
    ///     </para>
    /// </remarks>
    [Theory]
    [MemberData(nameof(PackedTaskAssemblies))]
    public void A_generated_task_assembly_is_packed_by_name_rather_than_left_to_a_glob(string package, string dll)
    {
        // Where the literal has to be depends on who packs this project's build folder.
        //
        // Most projects pack their own. Rask.Core and Rask.Tailwind do not — both are IsPackable=false
        // and their build integration is packed INTO every host package by a src/Rask*BuildPack.targets
        // file. A pack item in their own csproj would pack nothing, and satisfying this guard that way
        // would be the same false signal Rask_Core_does_not_pretend_to_pack_its_own_build_integration
        // exists to forbid. The guarantee is unchanged either way: some literal Include names the DLL,
        // so it is collected when the item is copied rather than when the project is evaluated.
        //
        // The build pack is FOUND rather than named. Hand-naming RaskCoreBuildPack.targets here is what
        // made this test fail the day a second pack appeared — it asked the wrong file whether the DLL
        // was listed, and would equally have passed a third pack that listed nothing at all.
        var unpackable = File.ReadAllText(Path.Combine(_repoRoot, "src", package, $"{package}.csproj"))
            .Contains("<IsPackable>false</IsPackable>", StringComparison.Ordinal);

        // Not just ANY build pack: the one that packs THIS project's build folder. Accepting a literal
        // from any pack would pass a DLL listed beside the wrong package's targets, which ships exactly
        // the broken package this test exists to catch.
        var owners = unpackable
            // Top-level src/ only, and deliberately not a recursive walk: the build packs sit directly
            // there, so there is nothing to prune and nothing under a template tree to trip over.
            ? Directory.GetFiles(Path.Combine(_repoRoot, "src"), "Rask*BuildPack.targets")
                .Where(path => XDocument.Load(path).Descendants("None").Any(e =>
                    (e.Attribute("Include")?.Value ?? string.Empty)
                        .Contains($@"{package}\build\", StringComparison.Ordinal)))
                .OrderBy(path => path, StringComparer.Ordinal).ToArray()
            : [Path.Combine(_repoRoot, "src", package, $"{package}.csproj")];

        Assert.True(
            owners.Length > 0,
            $"{package} is IsPackable=false, so a src/Rask*BuildPack.targets has to pack its build/ "
            + $"folder into the host packages — none names {package}\\build\\, so build/{dll} and the "
            + "targets that loads it ship nowhere.");

        var owner = string.Join(" or ", owners.Select(Path.GetFileName));

        var packItems = owners.SelectMany(path => XDocument.Load(path).Descendants("None"))
            .Where(e => (e.Attribute("Include")?.Value ?? string.Empty)
                .Contains(@"build\", StringComparison.Ordinal))
            .ToArray();

        var literal = packItems.FirstOrDefault(e =>
            (e.Attribute("Include")?.Value ?? string.Empty).EndsWith($@"build\{dll}", StringComparison.Ordinal));

        Assert.True(
            literal is not null,
            $"{owner} leaves build/{dll} to a glob, but build/{package}.targets loads it with a "
            + "UsingTask. A glob is expanded at evaluation, before the ProjectReference that produces the "
            + "DLL has built — so on a tree where it is not already on disk, pack SUCCEEDS and ships a "
            + $"package whose UsingTask points at a file that is not in it. Add: <None Include=\"build\\{dll}\" "
            + "Pack=\"true\" PackagePath=\"build\\\"/>.");

        Assert.Equal("true", literal!.Attribute("Pack")?.Value);
        Assert.Equal(@"build\", literal.Attribute("PackagePath")?.Value);

        // Any glob beside it must exclude the DLL, or once the file IS on disk it is collected twice.
        foreach (var glob in packItems.Where(e =>
                     (e.Attribute("Include")?.Value ?? string.Empty).Contains('*', StringComparison.Ordinal)))
        {
            Assert.Contains(dll, glob.Attribute("Exclude")?.Value ?? string.Empty, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     No <c>UsingTask</c> for a generated task assembly is gated on that assembly existing.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A <c>UsingTask</c> Condition is evaluated at project EVALUATION, which precedes the
    ///         build-order edge that produces the DLL. On a clean checkout the condition is false, the
    ///         task is never registered, and the first project that uses it fails with MSB4036 — "the
    ///         task was not found" — naming a task nobody wrote.
    ///     </para>
    ///     <para>
    ///         Structural, and it has to be: a tree that has built once has the DLL on disk, so the
    ///         guard is true and everything passes. The failure exists only on a machine that has never
    ///         built this repository, which no local run ever is by the time a suite executes. It cost
    ///         a red CI job on a green branch, on a rule this repository had already written down in
    ///         Rask.Wasm.targets.
    ///     </para>
    ///     <para>
    ///         Registering unconditionally is safe because AssemblyFile-based UsingTasks load lazily —
    ///         only when the task is invoked — and every target that invokes one is itself conditioned
    ///         on there being work to do.
    ///     </para>
    /// </remarks>
    [Theory]
    [MemberData(nameof(PackedTaskAssemblies))]
    public void A_generated_task_assembly_is_registered_unconditionally(string package, string dll)
    {
        var targets = Path.Combine(_repoRoot, "src", package, "build", $"{package}.targets");

        // Every declaration, not one: an assembly may expose several tasks, and the rule is about each
        // registration rather than about there being exactly one. Asserting a single element instead
        // made adding a second task to an existing assembly fail with "Sequence contains more than one
        // matching element", which says nothing about the contract being checked.
        var declarations = XDocument.Load(targets).Descendants("UsingTask")
            .Where(e => (e.Attribute("AssemblyFile")?.Value ?? string.Empty)
                .EndsWith(dll, StringComparison.Ordinal))
            .ToList();

        Assert.True(declarations.Count > 0, $"build/{package}.targets no longer declares a UsingTask for {dll}.");

        foreach (var declaration in declarations)
        {
            // A condition on a PROPERTY is fine — $(RaskWasm) is known at evaluation and says nothing
            // about what is on disk. What must not appear is a test of the DLL itself.
            var condition = declaration.Attribute("Condition")?.Value ?? string.Empty;
            var task = declaration.Attribute("TaskName")?.Value ?? "(unnamed)";

            Assert.False(
                condition.Contains("Exists(", StringComparison.Ordinal),
                $"build/{package}.targets gates its UsingTask for {task} ({dll}) on the file existing. "
                + "That is evaluated before the build-order edge that produces the DLL, so on a clean "
                + "checkout the task is never registered and the first project to use it fails with "
                + "MSB4036 — while any tree that has already built passes, which is what makes it "
                + "invisible locally. Register it unconditionally; an AssemblyFile UsingTask loads lazily.");
        }
    }

    [Fact]
    public void Rask_Core_is_the_Rask_package_and_ships_the_analyzers()
    {
        // For a year Core was IsPackable=false and its Pack="true" items were inert — which is how #544 hid.
        // It is the `Rask` package now, so the items are live and the analyzer payload ships from here, once:
        // a second package carrying the same generator hands csc two copies and the app fails with CS0101.
        var csproj = XDocument.Load(Path.Combine(_repoRoot, "src", "Rask.Core", "Rask.Core.csproj"));

        Assert.Equal("Rask", csproj.Descendants("PackageId").Single().Value);
        Assert.DoesNotContain(csproj.Descendants("IsPackable"), e => e.Value == "false");
        Assert.Contains(
            csproj.Descendants("Import"),
            e => (e.Attribute("Project")?.Value ?? string.Empty).EndsWith("RaskAnalyzerPack.targets", StringComparison.Ordinal));

        var otherShippers = SourceProjects()
            .Where(p => p.Key != "Rask.Core")
            .Where(p => TryLoad(p.Value)?.Descendants("Import")
                .Any(e => (e.Attribute("Project")?.Value ?? string.Empty).EndsWith("RaskAnalyzerPack.targets", StringComparison.Ordinal)) == true)
            .Select(p => p.Key)
            .ToList();
        Assert.Empty(otherShippers);
    }

    [Fact]
    public void The_core_build_integration_still_feeds_the_scoped_asset_generators()
    {
        // The other arm: someone renames or drops the globs and every assertion above stays green
        // while consumers silently lose the feature again. Both generators read only AdditionalFiles.
        var targets = XDocument.Load(Path.Combine(_repoRoot, "src", "Rask.Core", "build", "Rask.Core.targets"));

        var globs = targets.Descendants("AdditionalFiles")
            .Select(e => e.Attribute("Include")?.Value)
            .ToList();

        Assert.Contains(@"**\*.css", globs);

        // Scoped TypeScript reaches the generator by a different route than CSS, so the assertion has
        // to follow it. The .ts is globbed into a private item, compiled to obj/, and only the OUTPUT
        // becomes an AdditionalFile — carrying the source path as metadata. Asserting on the glob
        // alone would stay green if the AdditionalFiles contribution were dropped, and every consumer
        // would silently lose scoped assets with a build that still succeeds.
        var privateGlobs = targets.Descendants("_RaskScopedTs")
            .Select(e => e.Attribute("Include")?.Value)
            .ToList();

        Assert.Contains(@"**\*.ts", privateGlobs);
        Assert.Contains(globs, g => g is not null && g.Contains("_RaskCompiledScopedJs", StringComparison.Ordinal));

        var metadata = targets.Descendants("CompilerVisibleItemMetadata")
            .Select(e => (e.Attribute("Include")?.Value, e.Attribute("MetadataName")?.Value))
            .ToList();

        Assert.Contains(("AdditionalFiles", "RaskTsSource"), metadata);

        // The framework's own ambient declarations have to be compiled alongside a consumer's scoped
        // files, or every app calling a [JSInvokable] has to redeclare window.DotNet itself.
        var typeGlobs = targets.Descendants("_RaskScopedTsTypes")
            .Select(e => e.Attribute("Include")?.Value)
            .ToList();

        Assert.Contains(@"**\*.d.ts", typeGlobs);
        Assert.Contains(typeGlobs, g => g is not null && g.EndsWith("rask-globals.d.ts", StringComparison.Ordinal));

        // An author's .js must never reach csc: Rask no longer compiles one, and the only reason it
        // is globbed at all is so the generator can name it in RASK055.
        //
        // EndsWith rather than Contains, because `Resources\**\*.json` contains ".js" — the classic
        // substring assertion that matches the thing it was meant to exclude.
        Assert.DoesNotContain(globs, g => g is not null && g.EndsWith(".js", StringComparison.Ordinal));

        var visible = targets.Descendants("CompilerVisibleProperty")
            .Select(e => e.Attribute("Include")?.Value)
            .ToList();

        Assert.Contains("RaskScopedTsAutoInclude", visible);
        Assert.Contains("RaskStrayScopedJs", visible);
        Assert.Contains("RaskBuilderEntryInjection", visible);
        Assert.Contains("RaskEntries", visible);
    }

    /// <summary>
    ///     The TypeScript compile ships with the build integration, and pack fails loudly if it does not.
    /// </summary>
    /// <remarks>
    ///     A <c>&lt;None Include&gt;</c> of an absent file packs nothing and reports nothing, so the
    ///     first sign of a missing task assembly would be MSB4062 in a consumer's build, naming a file
    ///     they have never heard of. That is the same shape as #544, which hid for a year.
    /// </remarks>
    [Fact]
    public void The_typescript_compiler_task_ships_with_the_build_integration()
    {
        var pack = XDocument.Load(Path.Combine(_repoRoot, "src", "Rask.Core", "Rask.Core.csproj"));

        var packed = pack.Descendants("None")
            .Where(e => e.Attribute("Pack")?.Value == "true")
            .Select(e => e.Attribute("Include")?.Value ?? string.Empty)
            .ToList();

        // The task DLL by name; the ambient declarations ride in the build\** glob, which is what the
        // Exclude on that glob leaves in.
        Assert.Contains(packed, p => p.EndsWith("Rask.TypeScript.Tasks.dll", StringComparison.Ordinal));
        Assert.True(File.Exists(Path.Combine(_repoRoot, "src", "Rask.Core", "build", "rask-globals.d.ts")));

        // And the guard that turns a missing one into an error at pack time rather than at a
        // consumer's first build.
        var guarded = pack.Descendants("Error")
            .Select(e => e.Attribute("Condition")?.Value ?? string.Empty)
            .ToList();

        Assert.Contains(guarded, c => c.Contains("Rask.TypeScript.Tasks.dll", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Every host package ships its own copy of the analyzer payload, so an app that references two
    ///     of them hands csc the generator twice — from two package paths, which Roslyn reads as two
    ///     distinct generators. Both run, both emit <c>RaskBuilderSetters.g.cs</c>, and the build dies on
    ///     <c>CS0101 ... already contains a definition for RaskBuilderSetters&lt;Assembly&gt;</c>, pointing
    ///     at generated code the author never wrote.
    ///     <para>
    ///         Referencing two hosts is legal — any project that takes Rask.Wasm alongside Rask.Server —
    ///         and <c>_RaskDeduplicateAnalyzers</c> in the shared core targets is what keeps that buildable.
    ///     </para>
    ///     <para>
    ///         Structural, and cheap, for the same reason as everything else here: the behavioural proof is
    ///         <c>Generated_all_batteries_wasm_hosted_solution_builds</c>, which only runs behind
    ///         <c>RASK_CLI_BUILD_E2E=1</c>.
    ///     </para>
    /// </summary>
    [Fact]
    public void The_core_build_integration_deduplicates_the_analyzer_payload()
    {
        var targets = XDocument.Load(Path.Combine(_repoRoot, "src", "Rask.Core", "build", "Rask.Core.targets"));

        var target = Assert.Single(
            targets.Descendants("Target"),
            e => e.Attribute("Name")?.Value == "_RaskDeduplicateAnalyzers");

        // Must run before the compiler reads @(Analyzer), and after NuGet has contributed every
        // package's payload — BeforeTargets="CoreCompile" is the only point that is both.
        Assert.Equal("CoreCompile", target.Attribute("BeforeTargets")?.Value);

        // Both halves have to be there. Removing without re-adding would strip the generator entirely
        // and every factory would silently vanish; re-adding without removing is the bug itself.
        Assert.Contains(target.Descendants("Analyzer"), e => e.Attribute("Remove") is not null);
        Assert.Contains(target.Descendants("Analyzer"), e => e.Attribute("Include") is not null);
    }

    /// <summary>
    ///     The other arm of the same guard: the dedupe above names the two analyzer assemblies literally,
    ///     so renaming or adding one silently leaves it duplicated again. Asserted against the pack
    ///     fragment that decides what actually ships.
    /// </summary>
    [Fact]
    public void The_dedupe_covers_every_analyzer_assembly_the_host_packages_ship()
    {
        var pack = XDocument.Load(Path.Combine(_repoRoot, "src", "RaskAnalyzerPack.targets"));
        var packed = pack.Descendants("None")
            .Select(e => e.Attribute("Include")?.Value)
            .Where(v => v is not null && v.Contains(".dll", StringComparison.Ordinal))
            // The MSBuild paths use backslashes, which are not separators on Unix — so split on the
            // literal rather than asking Path, which would hand back the whole string here and make
            // every assertion below trivially compare against a path that contains the name anyway.
            .Select(v => Path.GetFileNameWithoutExtension(v!.Replace('\\', '/')))
            .ToList();

        Assert.NotEmpty(packed);

        var targets = File.ReadAllText(Path.Combine(_repoRoot, "src", "Rask.Core", "build", "Rask.Core.targets"));
        foreach (var assembly in packed)
        {
            Assert.True(
                targets.Contains($"'{assembly}'", StringComparison.Ordinal),
                $"{assembly}.dll is packed into analyzers/dotnet/cs/ by every host package, but "
                + "_RaskDeduplicateAnalyzers in Rask.Core.targets does not name it — an app referencing "
                + "two host packages will load it twice and fail to compile with CS0101.");
        }
    }

    /// <summary>
    ///     Every target that invokes a task loaded from a generated <c>*.Tasks.dll</c> must first wait for
    ///     the project references that produce it.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Packages register MSBuild tasks from an assembly sitting next to their own
    ///         <c>.targets</c> — <c>Rask.TypeScript.Tasks.dll</c>, <c>Rask.Tailwind.Tasks.dll</c>,
    ///         <c>Rask.Wasm.Tasks.dll</c> among them. Every one is gitignored and
    ///         generated — copied there by a <c>CopyTaskAssemblyTo...</c> target on a
    ///         <c>ReferenceOutputAssembly="false"</c> project reference, an edge honoured at
    ///         <c>ResolveProjectReferences</c>. A target that runs before that edge — anything hanging off
    ///         <c>PrepareForBuild</c> or <c>BeforeBuild</c>, both ahead of <c>CoreBuild</c> — invokes a task
    ///         whose assembly nothing has produced yet and dies with <c>MSB4062</c> naming a file the author
    ///         has never heard of.
    ///     </para>
    ///     <para>
    ///         Not hypothetical: it took <c>main</c> red for <c>pages</c> and <c>nightly</c>, and with them
    ///         the docs deploy and the nightly prerelease (#878). It hid because the DLL is generated — a
    ///         tree that has already built has it on disk, and the <i>failed</i> build leaves it behind, so
    ///         re-running the identical command passes. Solution builds order the task project first, so
    ///         every local gate was green; only a single-project <c>dotnet publish</c> from a clean tree
    ///         could see it.
    ///     </para>
    ///     <para>
    ///         The guarded task names are <i>derived</i> from the <c>UsingTask</c> declarations rather than
    ///         listed, and the scan covers the whole repository rather than <c>src/</c>, because both of
    ///         those shortcuts rot — a fifth task package, or a bundle target added to a sample, would sit
    ///         outside a hand-written list and the guard would stay green while the build broke. The
    ///         requirement is satisfied by <c>ResolveProjectReferences</c> or by <c>ResolveReferences</c>,
    ///         which depends on it; <c>_RaskBakeScopedStaticWebAssets</c> already used the latter.
    ///     </para>
    /// </remarks>
    [Fact]
    public void Every_generated_task_call_site_waits_for_the_reference_that_produces_it()
    {
        var buildFiles = EnumerateBuildFiles().ToList();

        // Task names come from the UsingTask declarations that load an assembly sitting next to the
        // .targets file — the shape every generated task DLL in this repo uses.
        var guarded = new HashSet<string>(StringComparer.Ordinal);

        foreach (var doc in buildFiles.Select(TryLoad).OfType<XDocument>())
        {
            foreach (var usingTask in doc.Descendants().Where(e => e.Name.LocalName == "UsingTask"))
            {
                var assemblyFile = usingTask.Attribute("AssemblyFile")?.Value ?? string.Empty;
                var taskName = usingTask.Attribute("TaskName")?.Value ?? string.Empty;

                if (assemblyFile.Contains("MSBuildThisFileDirectory", StringComparison.Ordinal)
                    && assemblyFile.EndsWith(".Tasks.dll", StringComparison.Ordinal)
                    && taskName.Length > 0)
                {
                    // <UsingTask TaskName="Ns.Sub.TheTask"/> is invoked in a target as <TheTask/>.
                    guarded.Add(taskName[(taskName.LastIndexOf('.') + 1)..]);
                }
            }
        }

        Assert.True(guarded.Count >= 4, $"expected at least 4 generated task DLLs, found {guarded.Count}");

        var callSites = 0;

        foreach (var file in buildFiles)
        {
            if (TryLoad(file) is not { } doc)
            {
                continue;
            }

            foreach (var target in doc.Descendants().Where(e => e.Name.LocalName == "Target"))
            {
                var invoked = target.Descendants()
                    .Select(e => e.Name.LocalName)
                    .Where(guarded.Contains)
                    .ToList();

                if (invoked.Count == 0)
                {
                    continue;
                }

                callSites++;

                var name = target.Attribute("Name")?.Value ?? "(unnamed)";
                var dependsOn = target.Attribute("DependsOnTargets")?.Value ?? string.Empty;

                Assert.True(
                    dependsOn.Contains("ResolveProjectReferences", StringComparison.Ordinal)
                    || dependsOn.Contains("ResolveReferences", StringComparison.Ordinal),
                    $"{Path.GetFileName(file)}: target '{name}' invokes {invoked[0]} without waiting for "
                    + "ResolveProjectReferences (or ResolveReferences, which depends on it). That task's "
                    + "assembly is a generated *.Tasks.dll produced by exactly that reference edge, so on a "
                    + "tree that has not built before the build dies with MSB4062 naming a file nobody "
                    + "wrote (#878).");
            }
        }

        // A rule that matches nothing passes vacuously, so the floor is the count as it stands. If this
        // trips, ask why the number moved before lowering it — a scan that has stopped finding files
        // looks exactly like a codebase that has stopped needing the guard.
        Assert.True(callSites >= 12, $"expected at least 12 generated-task call sites, found {callSites}");
    }

    /// <summary>Every MSBuild file in the repo that is ours, skipping build output and nested worktrees.</summary>
    [Fact]
    public void Razor_SDK_packages_that_ship_their_own_build_props_disable_the_generated_one()
    {
        // The Static Web Assets SDK auto-generates build/<PackageId>.props to import its wiring. A
        // project that ALSO hand-writes that file has two producers for one package path: the SDK's
        // is packed first and the hand-written one is dropped with NU5118, so the package ships a
        // ~160-byte import shim where the real props should be. Every consumer-facing property the
        // .targets stands on silently vanishes.
        //
        // Nothing else in the repo can see this. In-repo builds import the real file straight off
        // disk via Directory.Build.props, so build, unit and E2E all pass; only `dotnet pack`
        // notices, and only the nightly/release workflows pack. Rask.Bootstrap hit it first,
        // and a second package repeated it. Hence a contract, not a comment.
        var offenders = new List<string>();

        foreach (var csproj in RepoFiles.EnumerateSourceFiles(Path.Combine(_repoRoot, "src")).Where(f => f.EndsWith(".csproj", StringComparison.Ordinal)))
        {
            var doc = TryLoad(csproj);
            if (doc?.Root is null)
                continue;

            var sdk = doc.Root.Attribute("Sdk")?.Value;
            if (sdk is null || !sdk.Contains("Razor", StringComparison.Ordinal))
                continue;

            var dir = Path.GetDirectoryName(csproj)!;
            var packageId = doc.Root.Descendants("PackageId").FirstOrDefault()?.Value
                            ?? Path.GetFileNameWithoutExtension(csproj);

            // Only a project that hand-writes the file has a collision to avoid.
            if (!File.Exists(Path.Combine(dir, "build", $"{packageId}.props")))
                continue;

            var disabled = doc.Root
                .Descendants("StaticWebAssetsDisableProjectBuildPropsFileGeneration")
                .Any(e => string.Equals(e.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase));

            if (!disabled)
                offenders.Add($"{packageId} hand-writes build/{packageId}.props but does not set "
                              + "StaticWebAssetsDisableProjectBuildPropsFileGeneration, so pack drops it "
                              + "for the SDK-generated shim (NU5118).");
        }

        Assert.True(offenders.Count == 0, string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void Hand_written_build_props_import_the_static_web_asset_wiring_they_replaced()
    {
        // Disabling the generated props means taking over its job. The SDK still packs
        // build/Microsoft.AspNetCore.StaticWebAssets*.props, but nothing imports them unless our file
        // does - and without them a consumer gets no URL for the package's wwwroot assets, so every
        // script the package ships fails with a 404 that points nowhere near this file.
        string[] required =
        [
            "Microsoft.AspNetCore.StaticWebAssets.props",
            "Microsoft.AspNetCore.StaticWebAssetEndpoints.props",
        ];

        var offenders = new List<string>();

        foreach (var csproj in RepoFiles.EnumerateSourceFiles(Path.Combine(_repoRoot, "src")).Where(f => f.EndsWith(".csproj", StringComparison.Ordinal)))
        {
            var doc = TryLoad(csproj);
            if (doc?.Root is null)
                continue;

            var disabled = doc.Root
                .Descendants("StaticWebAssetsDisableProjectBuildPropsFileGeneration")
                .Any(e => string.Equals(e.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase));

            if (!disabled)
                continue;

            var dir = Path.GetDirectoryName(csproj)!;
            var packageId = doc.Root.Descendants("PackageId").FirstOrDefault()?.Value
                            ?? Path.GetFileNameWithoutExtension(csproj);
            var props = Path.Combine(dir, "build", $"{packageId}.props");

            if (!File.Exists(props))
            {
                offenders.Add($"{packageId} disables the generated build props but ships no build/{packageId}.props to replace it.");
                continue;
            }

            var text = File.ReadAllText(props);

            foreach (var import in required)
            {
                if (!text.Contains(import, StringComparison.Ordinal))
                    offenders.Add($"{packageId}: build/{packageId}.props does not import {import}, so consumers get no static web assets.");
            }
        }

        Assert.True(offenders.Count == 0, string.Join(Environment.NewLine, offenders));
    }

    private static IEnumerable<string> EnumerateBuildFiles()
    {
        string[] skip = ["obj", "bin", "node_modules", ".git", ".claude", ".agents", "artifacts"];

        // Pruned as it descends rather than filtered afterwards — see RepoFiles. `skip` below is kept
        // as the authority on what counts; the two lists agree, and this one merely stops the walk from
        // entering the directories the other was about to discard.
        return RepoFiles
            .EnumerateSourceFiles(_repoRoot)
            .Where(f => f.EndsWith(".csproj", StringComparison.Ordinal)
                        || f.EndsWith(".targets", StringComparison.Ordinal)
                        || f.EndsWith(".props", StringComparison.Ordinal))
            .Where(f => !Path.GetRelativePath(_repoRoot, f)
                .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(segment => skip.Contains(segment, StringComparer.Ordinal)))
            .OrderBy(f => f, StringComparer.Ordinal);
    }

    private static XDocument? TryLoad(string file)
    {
        try
        {
            return XDocument.Load(file);
        }
        catch (System.Xml.XmlException)
        {
            return null;   // not every MSBuild-shaped file in the tree is ours to parse
        }
    }
}
