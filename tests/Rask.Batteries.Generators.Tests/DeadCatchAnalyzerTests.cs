using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK298: a catch of KeyNotFoundException or InvalidOperationException a Rask read or write never reaches.</summary>
public sealed class DeadCatchAnalyzerTests
{
    private static string Source(string body) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Threading.Tasks;
        using Rask;
        using Rask.Data;
        namespace Fleet;
        public sealed class Company : Aggregate<Guid>
        {
            private Company() { }
            public string Name { get; private set; } = "";
        }
        public static class CompanyWrites
        {
            extension(Company)
            {
                public static Task Delete(Guid id) => Task.CompletedTask;
                public static Task<Company> Find(Guid id) => Task.FromResult<Company>(null!);
            }
        }
        public static class CompaniesPage
        {
            public static void Toast(string text) { }
            public static async Task Run(Guid id, ModelQuery<Company> query, Dictionary<Guid, string> names)
            {
                {{body}}
            }
        }
        """;

    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string body) =>
        ModelStateAnalyzerHarness.RunAsync(new DeadCatchAnalyzer(), Source(body));

    [Theory]
    [InlineData("try { await Company.Delete(id); Toast(\"Deleted.\"); } catch (KeyNotFoundException) { }", "KeyNotFoundException")]
    [InlineData("try { var c = await Company.Find(id); Toast(c.Name); } catch (InvalidOperationException) { Toast(\"Gone.\"); }", "InvalidOperationException")]
    [InlineData("try { var c = await query.Where(x => x.Name == \"a\").First(); } catch (KeyNotFoundException e) { Toast(e.Message); }", "KeyNotFoundException")]
    [InlineData("try { await query; } catch (System.Collections.Generic.KeyNotFoundException) { }", "System.Collections.Generic.KeyNotFoundException")]
    [InlineData("try { await Company.Find(id).ConfigureAwait(false); } catch (InvalidOperationException) when (id != Guid.Empty) { }", "InvalidOperationException")]
    public async Task A_catch_around_an_awaited_Rask_read_or_write_that_Rask_never_throws_is_RASK298(string body, string flagged)
    {
        var source = body;

        var diagnostics = await Analyzed(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK298", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal(flagged, diagnostic.Flagged());
        Assert.Contains("Rask throws NotFound for a row that is not there", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("try { await Company.Delete(id); } catch (NotFound) { }")]
    [InlineData("try { Toast(names[id]); await Company.Delete(id); } catch (KeyNotFoundException) { }")]
    [InlineData("try { await query.Single(); } catch (InvalidOperationException) { }")]
    [InlineData("try { var c = await Company.Find(id); var n = new List<int>().First(); } catch (InvalidOperationException) { }")]
    [InlineData("try { await Company.Delete(id); } catch (InvalidOperationException) { }")]
    [InlineData("try { await Task.Delay(1); } catch (KeyNotFoundException) { }")]
    [InlineData("try { Func<Task> later = () => Company.Delete(id); await Task.Delay(1); } catch (KeyNotFoundException) { }")]
    [InlineData("try { _ = Company.Delete(id); } catch (KeyNotFoundException) { }")]
    public async Task A_catch_that_can_still_be_reached_is_left_alone(string body)
    {
        var source = body;

        var diagnostics = await Analyzed(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task An_app_that_sets_RaskStrict_is_refused_a_dead_catch()
    {
        var strict = StrictConfig.Severity("RASK298");

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new DeadCatchAnalyzer(),
            Source("try { await Company.Delete(id); } catch (KeyNotFoundException) { }"),
            options => options.WithSpecificDiagnosticOptions([new("RASK298", strict)]));

        Assert.Equal(ReportDiagnostic.Error, strict);
        Assert.Equal(DiagnosticSeverity.Error, Assert.Single(diagnostics).Severity);
    }
}
