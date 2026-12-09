using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;

namespace Rask.Core;

// The app a test project tests: the project it references whose entry point runs a Rask host. Rask.Testing's Rendered.Visit
// boots it, and the app's tests read its clock from it (AppClockAdoption) — so a test runs as the app it tests does.
internal static class AppUnderTest
{
    // Looked up once: the test project's references do not change while it runs.
    private static readonly Lazy<Assembly?> Found = new(Find);

    // What a test project references and an app never does.
    private static readonly string[] TestFrameworks = ["xunit", "Microsoft.VisualStudio.TestPlatform", "Microsoft.Testing.Platform", "nunit", "MSTest"];

    /// <summary>The app's assembly, or <c>null</c> when no project this process references is a Rask app.</summary>
    internal static Assembly? Assembly => Found.Value;

    // Found through the test's own deps file rather than the loaded assemblies: a test that only calls Rendered.Visit("/")
    // names no type of the app, so nothing has loaded it yet. The test project's own entry point (the test SDK's)
    // references no host, and a test project that compiles the app's sources in (the wasm template) references none
    // either — both find none.
    private static Assembly? Find() =>
        ProjectReferences()
            .Select(static name => TryLoad(name))
            .FirstOrDefault(static a => a is { EntryPoint: not null } && IsAnApp(a));

    // An app references Rask.Server and no test framework. The test project is in its own deps file too, with the test
    // SDK's entry point — and it references Rask.Server as soon as it compiles anything of it in: a context it declares
    // gets a generated design-time factory over UseRaskDatabase. Taken for the app, its Main would run the tests' runner
    // instead of the app's Program.cs, and nothing would boot.
    [UnconditionalSuppressMessage(
        "Trimming", "IL2026",
        Justification = "Read only in a test process, from its deps file, which no trimmed app has: there the lookup finds no app before this runs.")]
    private static bool IsAnApp(Assembly assembly)
    {
        var references = assembly.GetReferencedAssemblies();
        return references.Any(static r => string.Equals(r.Name, "Rask.Server", StringComparison.Ordinal))
               && !references.Any(static r => r.Name is { } name && TestFrameworks.Any(f => name.StartsWith(f, StringComparison.Ordinal)));
    }

    private static IEnumerable<string> ProjectReferences()
    {
        if (AppContext.GetData("APP_CONTEXT_DEPS_FILES") is not string files)
        {
            yield break;
        }

        foreach (var file in files.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!File.Exists(file))
            {
                continue;
            }

            using var deps = JsonDocument.Parse(File.ReadAllText(file));
            if (!deps.RootElement.TryGetProperty("libraries", out var libraries))
            {
                continue;
            }

            foreach (var library in libraries.EnumerateObject())
            {
                if (library.Value.TryGetProperty("type", out var type) &&
                    string.Equals(type.GetString(), "project", StringComparison.Ordinal))
                {
                    yield return library.Name.Split('/', 2)[0];
                }
            }
        }
    }

    private static Assembly? TryLoad(string name)
    {
        try
        {
            return Assembly.Load(new AssemblyName(name));
        }
        catch (IOException)
        {
            return null;
        }
        catch (BadImageFormatException)
        {
            return null;
        }
    }
}
