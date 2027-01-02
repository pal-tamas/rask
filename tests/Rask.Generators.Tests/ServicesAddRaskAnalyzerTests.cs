using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK372 — <c>builder.Services.AddRask(…)</c> on a host builder moves to <c>builder.AddRask(…)</c>, which registers
///     the app's own classes once the host is built, after everything <c>Program.cs</c> said.
/// </summary>
public sealed class ServicesAddRaskAnalyzerTests
{
    private static string Program(string body) => $$"""
                                                   using System;
                                                   using Microsoft.AspNetCore.Builder;
                                                   using Microsoft.Extensions.DependencyInjection;
                                                   using Microsoft.Extensions.Hosting;
                                                   using Rask;
                                                   using Rask.Server;
                                                   using Rask.Values;

                                                   public static class Program
                                                   {
                                                       public static void Main()
                                                       {
                                                           var builder = WebApplication.CreateBuilder();
                                                           {{body}}
                                                       }
                                                   }
                                                   """;

    [Fact]
    public async Task The_service_collection_s_AddRask_on_a_web_builder_is_RASK372()
    {
        var source = Program("builder.Services.AddRask();");

        var diagnostics = await Diagnostics(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.StartsWith("Call AddRask on the builder: 'builder.AddRask(…)'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Any_host_application_builder_is_reported_too()
    {
        var source = Program("var host = Host.CreateApplicationBuilder(); host.Services.AddRask(culture: Culture.Hu);");

        var diagnostics = await Diagnostics(source);

        Assert.Single(diagnostics);
    }

    [Theory]
    [InlineData("builder.AddRask();")]
    [InlineData("builder.AddRask(culture: Culture.Hu, timeZone: \"Europe/Budapest\");")]
    [InlineData("new ServiceCollection().AddRask();")]
    [InlineData("IServiceCollection services = builder.Services; services.AddRask();")]
    public async Task The_builder_s_form_and_a_bare_collection_are_not_reported(string body)
    {
        var source = Program(body);

        var diagnostics = await Diagnostics(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task The_fix_moves_the_call_to_the_builder_keeping_every_argument()
    {
        var source = Program("""builder.Services.AddRask(culture: Culture.Hu, timeZone: "Europe/Budapest", storedTimes: StoredTimes.Local);""");

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new ServicesAddRaskAnalyzer(), new BuilderAddRaskCodeFixProvider(), "RASK372", source);

        Assert.Contains("""builder.AddRask(culture: Culture.Hu, timeZone: "Europe/Budapest", storedTimes: StoredTimes.Local);""",
            fixedSource, StringComparison.Ordinal);
        Assert.DoesNotContain("Services.AddRask", fixedSource, StringComparison.Ordinal);
        Assert.Empty(await Diagnostics(fixedSource));
    }

    [Fact]
    public async Task Fix_all_moves_every_call_in_the_document()
    {
        var source = Program("""
                             builder.Services.AddRask(configureServer: o => o.ShutdownDrainTimeout = TimeSpan.Zero);
                             var other = WebApplication.CreateBuilder();
                             other.Services.AddRask();
                             """);

        var fixedSource = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new ServicesAddRaskAnalyzer(), new BuilderAddRaskCodeFixProvider(), "RASK372", source);

        Assert.Contains("builder.AddRask(configureServer: o => o.ShutdownDrainTimeout = TimeSpan.Zero);", fixedSource, StringComparison.Ordinal);
        Assert.Contains("other.AddRask();", fixedSource, StringComparison.Ordinal);
        Assert.Empty(await Diagnostics(fixedSource));
    }

    private static async Task<ImmutableArray<Diagnostic>> Diagnostics(string source)
    {
        var compilation = CSharpCompilation.Create(
            "TestProgram",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable));

        var analyzers = ImmutableArray.Create<DiagnosticAnalyzer>(new ServicesAddRaskAnalyzer());
        var all = await compilation.WithAnalyzers(analyzers).GetAnalyzerDiagnosticsAsync();
        return all.Where(static d => d.Id == "RASK372").ToImmutableArray();
    }
}
