using Rask.Cli.Scaffolding;

namespace Rask.Cli.Tests;

/// <summary>
///     Every battery is reached through a static facade — <c>Cache.Remember(key, load)</c>,
///     <c>Mail.Send(email)</c>, <c>Jobs.Enqueue(job)</c> — and each one lives in its own namespace, because
///     a type named <c>Cache</c> cannot share a name with the namespace <c>Rask.Cache</c> it would then sit
///     in. So the facades cannot ride on the <c>using Rask;</c> that carries <c>Ui</c>, and without a global
///     using of their own the line every guide shows would not compile in a scaffolded app.
/// </summary>
/// <remarks>
///     Asserted here rather than left to the build gates because NOTHING scaffolded calls a facade: the
///     templates only mention them in comments, and the tutorial chapters that do call them are the elided
///     snippets the tutorial walk cannot write as files. The gap was invisible to every gate in the repo.
/// </remarks>
public class ScaffoldedGlobalUsingsTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "rask-globalusings-tests");

    [Fact]
    public void A_battery_that_is_on_is_global_used_so_its_facade_needs_no_import()
    {
        var usings = GlobalUsings(new ServerBatteries
        {
            Data = true,
        });

        Assert.Contains("global using Rask.Background;", usings, StringComparison.Ordinal);
        Assert.Contains("global using Rask.Mailing;", usings, StringComparison.Ordinal);
        Assert.Contains("global using Rask.Caching;", usings, StringComparison.Ordinal);
        Assert.Contains("global using Rask.Storage;", usings, StringComparison.Ordinal);
        Assert.Contains("global using Rask.Logging;", usings, StringComparison.Ordinal);
        Assert.Contains("global using Rask.Cqrs;", usings, StringComparison.Ordinal);
    }

    [Fact]
    public void An_always_on_batterys_namespace_is_there_without_the_database()
    {
        // Rask.Server references every battery's package, so the namespace exists, and the battery is on, whatever
        // --no-data took.
        var withoutData = new ServerBatteries();

        var usings = GlobalUsings(withoutData);

        Assert.Contains("global using Rask.Mailing;", usings, StringComparison.Ordinal);
        Assert.Contains("global using Rask.Caching;", usings, StringComparison.Ordinal);
        Assert.Contains("global using Rask.Storage;", usings, StringComparison.Ordinal);
        Assert.Contains("global using Rask.Logging;", usings, StringComparison.Ordinal);
        Assert.Contains("global using Rask.Cqrs;", usings, StringComparison.Ordinal);
    }

    [Fact]
    public void The_jobs_namespace_comes_with_the_database_and_goes_with_it()
    {
        var withData = GlobalUsings(new ServerBatteries { Data = true });

        var withoutData = GlobalUsings(new ServerBatteries());

        Assert.Contains("global using Rask.Background;", withData, StringComparison.Ordinal);
        Assert.DoesNotContain("global using Rask.Background;", withoutData, StringComparison.Ordinal);
    }

    [Fact]
    public void The_framework_front_door_is_there_whatever_is_switched_off()
    {
        var usings = GlobalUsings(new ServerBatteries());

        Assert.Contains("global using Rask;", usings, StringComparison.Ordinal);
        Assert.Contains("global using static Rask.Markup;", usings, StringComparison.Ordinal);
        Assert.DoesNotContain("rask:if", usings, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("server")]
    [InlineData("wasm")]
    [InlineData("wasm-hosted")]
    public void A_page_reaches_routing_forms_and_the_browser_with_no_using_of_its_own(string template)
    {
        string[] everyday = ["Routing", "Forms", "Browser", "Live", "Authentication"];

        var result = template switch
        {
            "wasm" => ProjectGenerator.GenerateWasm(Root, "App", pwa: true, docker: false, "1.0.0", new ServerBatteries()),
            "wasm-hosted" => ProjectGenerator.GenerateWasmHosted(Root, "App", new ServerBatteries(), "1.0.0"),
            _ => ProjectGenerator.GenerateServer(Root, "App", new ServerBatteries(), "1.0.0"),
        };
        var files = result.Files.Where(f => f.Path.EndsWith(".cs", StringComparison.Ordinal)).ToList();

        // A wasm-hosted app has two: the pages are the client's, so its file is the one they read.
        var components = files.Single(f => f.Path.EndsWith(
            template == "wasm-hosted" ? Path.Combine("Client", "GlobalUsings.cs") : "GlobalUsings.cs",
            StringComparison.Ordinal));
        foreach (var name in everyday)
        {
            Assert.Contains($"global using Rask.Core.{name};", components.Content, StringComparison.Ordinal);
        }

        var repeats = files
            .Where(f => everyday.Any(n => f.Content.Contains($"\nusing Rask.Core.{n};", StringComparison.Ordinal)
                                          || f.Content.StartsWith($"using Rask.Core.{n};", StringComparison.Ordinal)))
            .Select(f => f.Path);
        Assert.Empty(repeats);
    }

    private static string GlobalUsings(ServerBatteries batteries)
    {
        var result = ProjectGenerator.GenerateServer(Root, "App", batteries, "1.0.0");
        var file = result.Files.Single(f => Path.GetFileName(f.Path) == "GlobalUsings.cs");
        return file.Content;
    }
}
