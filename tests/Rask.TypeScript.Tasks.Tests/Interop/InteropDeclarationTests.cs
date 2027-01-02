namespace Rask.TypeScript.Tasks.Tests.Interop;

/// <summary>
///     The TypeScript declarations of .NET's JS interop are the ones its C# states.
/// </summary>
/// <remarks>
///     <para>
///         <c>rask-interop.generated.d.ts</c> and <c>rask-interop.generated.ts</c> are committed, so an editor and the
///         runtime type-check (<see cref="ScopedTypeScriptTypeCheckTests" />) read them like any other source. This
///         holds them to the <c>[JSExport]</c> and <c>[JSImport]</c> declarations they are written from: a method added,
///         renamed or retyped in C# fails here until the files are rewritten, and the type-check then fails every
///         TypeScript caller or module that no longer agrees.
///     </para>
///     <para>
///         To rewrite them after an intended change:
///         <c>RASK_UPDATE_GOLDEN=1 dotnet test tests/Rask.TypeScript.Tasks.Tests --filter FullyQualifiedName~InteropDeclarationTests</c>,
///         then read the diff — or paste the content this test prints when it fails in CI.
///     </para>
/// </remarks>
public sealed class InteropDeclarationTests
{
    [Fact]
    public void The_committed_interop_declarations_are_what_the_CSharp_declares()
    {
        var root = PinnedTools.RepositoryRoot();
        var surface = InteropDeclarations.Read(root);
        (string Path, string Content)[] generated =
        [
            (InteropDeclarations.DeclarationsPath, InteropDeclarations.Declarations(surface)),
            (InteropDeclarations.ConformancePath, InteropDeclarations.Conformance(surface)),
        ];

        var stale = Refresh(root, generated);

        Assert.True(
            stale.Count == 0,
            "The interop declarations differ from the [JSExport]/[JSImport] methods in src/**/*.cs. Rewrite them with "
            + "RASK_UPDATE_GOLDEN=1 dotnet test tests/Rask.TypeScript.Tasks.Tests --filter FullyQualifiedName~InteropDeclarationTests, "
            + "or replace each file with the content below:" + Environment.NewLine
            + string.Join(Environment.NewLine, stale.Select(f => $"===== {f.Path} ====={Environment.NewLine}{f.Content}")));
    }

    [Fact]
    public void The_scan_finds_the_exports_and_imports_the_browser_runtime_is_built_on()
    {
        var root = PinnedTools.RepositoryRoot();

        var surface = InteropDeclarations.Read(root);

        // Guards the guard: a scan that found nothing would write two empty files and pass.
        Assert.Contains(surface.Exports, e => e is { Namespace: "Rask.Wasm", Class: "JSInterop", Member: "Dispatch(json: Uint8Array): Promise<void>;" });
        Assert.Contains(surface.Imports, i => i is { Module: "rask", Member: "applyRender: (payload: RaskMemoryView) => void;" });
        Assert.All(surface.Imports, i => Assert.True(
            InteropDeclarations.ModuleSources.ContainsKey(i.Module),
            $"{i.File} imports from module \"{i.Module}\", which InteropDeclarations.ModuleSources does not place."));
    }

    [Fact]
    public void Each_placed_module_source_exists_and_the_worker_holds_its_imports_where_it_builds_them()
    {
        var root = PinnedTools.RepositoryRoot();

        var missing = InteropDeclarations.ModuleSources.Values.OfType<string>()
            .Where(source => !File.Exists(Path.Combine(root, source)))
            .ToList();
        var worker = File.ReadAllText(Path.Combine(root, "src", "Rask.Wasm", "Resources", "rask-worker.ts"));

        Assert.Empty(missing);
        // "rask-worker" is the one module that is an object, not a module, so the generated check cannot import it.
        Assert.Contains("{answer} satisfies RaskWorkerModuleImports", worker, StringComparison.Ordinal);
    }

    // Parsed as the browser build compiles it: the export in the #else branch is the non-browser stub's, never the browser's.
    [Fact]
    public void Each_CSharp_type_becomes_the_value_JavaScript_holds_for_it()
    {
        const string source = """
            namespace Rask.Sample;
            internal static partial class Bridge
            {
                private const string Module = "sample";
            #if RASK_BROWSER
                [JSExport]
                public static Task<string> Ask(string? who, int count, bool all, byte[] frame, string[] names) => null!;
            #else
                [JSExport]
                public static Task<string> OffTheBrowser(long ignored) => null!;
            #endif
                [JSImport("give", Module)]
                [return: JSMarshalAs<JSType.Promise<JSType.Any>>]
                private static partial Task<object?> Give([JSMarshalAs<JSType.MemoryView>] Span<byte> view, JSObject target);
                [JSImport("listen", "other")]
                private static partial void Listen([JSMarshalAs<JSType.Function<JSType.String>>] Action<string> heard, string @default);
            }
            """;

        var surface = InteropDeclarations.Parse("src/Rask.Sample/Bridge.cs", source);

        var export = Assert.Single(surface.Exports);
        Assert.Equal(("Rask.Sample", "Rask.Sample", "Bridge"), (export.Assembly, export.Namespace, export.Class));
        Assert.Equal("Ask(who: string | null, count: number, all: boolean, frame: Uint8Array, names: string[]): Promise<string>;", export.Member);
        Assert.Equal(
            new[]
            {
                "sample give: (view: RaskMemoryView, target: object) => Promise<unknown>;",
                "other listen: (heard: (arg0: string) => void, default_: string) => void;",
            },
            surface.Imports.Select(i => i.Module + " " + i.Member));
    }

    [Fact]
    public void A_type_the_generator_does_not_know_fails_naming_the_method_and_the_type()
    {
        const string source = """
            namespace Rask.Sample;
            internal static partial class Bridge
            {
                [JSExport]
                public static long Ticks() => 0;
            }
            """;

        var error = Record.Exception(() => InteropDeclarations.Parse("src/Rask.Sample/Bridge.cs", source));

        var unknown = Assert.IsType<InvalidOperationException>(error);
        Assert.Contains("Ticks", unknown.Message, StringComparison.Ordinal);
        Assert.Contains("'long'", unknown.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_module_no_source_is_placed_for_fails_the_conformance_naming_the_module()
    {
        const string source = """
            namespace Rask.Sample;
            internal static partial class Bridge
            {
                [JSImport("go", "nowhere")]
                private static partial void Go();
            }
            """;
        var surface = InteropDeclarations.Parse("src/Rask.Sample/Bridge.cs", source);

        var error = Record.Exception(() => InteropDeclarations.Conformance(surface));

        var unplaced = Assert.IsType<InvalidOperationException>(error);
        Assert.Contains("\"nowhere\"", unplaced.Message, StringComparison.Ordinal);
    }

    // The runtime type-check then fails on a name the browser does not have.
    [Fact]
    public void A_function_of_the_browsers_own_is_held_to_being_one()
    {
        const string source = """
            namespace Rask.Sample;
            internal static partial class Bridge
            {
                [JSImport("globalThis.document.getElementById")]
                private static partial JSObject? Find(string id);
            }
            """;

        var surface = InteropDeclarations.Parse("src/Rask.Sample/Bridge.cs", source);

        Assert.Empty(surface.Imports);
        Assert.Contains("    typeof globalThis.document.getElementById,\n", InteropDeclarations.Conformance(surface), StringComparison.Ordinal);
    }

    [Fact]
    public void An_import_of_no_module_that_is_not_the_browsers_fails_naming_the_method()
    {
        const string source = """
            namespace Rask.Sample;
            internal static partial class Bridge
            {
                [JSImport("go")]
                private static partial void Go();
            }
            """;

        var error = Record.Exception(() => InteropDeclarations.Parse("src/Rask.Sample/Bridge.cs", source));

        Assert.Contains("Go names no module", Assert.IsType<InvalidOperationException>(error).Message, StringComparison.Ordinal);
    }

    // Writes each file when RASK_UPDATE_GOLDEN=1; otherwise returns the ones the committed copy differs from.
    private static List<(string Path, string Content)> Refresh(string root, (string Path, string Content)[] generated)
    {
        if (Environment.GetEnvironmentVariable("RASK_UPDATE_GOLDEN") == "1")
        {
            foreach (var (path, content) in generated)
            {
                File.WriteAllText(Path.Combine(root, path), content);
            }

            return [];
        }

        return generated
            .Where(f => !File.Exists(Path.Combine(root, f.Path))
                        || File.ReadAllText(Path.Combine(root, f.Path)).ReplaceLineEndings("\n") != f.Content)
            .ToList();
    }
}
