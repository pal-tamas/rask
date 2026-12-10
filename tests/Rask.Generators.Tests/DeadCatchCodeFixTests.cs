using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK298 quick-fix: an empty dead catch is deleted, one with a body catches NotFound.</summary>
public class DeadCatchCodeFixTests
{
    private static readonly string[] Assemblies =
        ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    private static string Source(string body, string usings = "using Rask;") => $$"""
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        {{usings}}
        using Rask.Data;
        namespace Fleet;
        public sealed class Company : Aggregate<Guid>
        {
            private Company() { }
        }
        public sealed class CompanyGone : NotFoundCase
        {
        }
        public abstract class NotFoundCase : global::Rask.NotFound
        {
            public override string Sentence => "Gone.";
        }
        public static class CompanyWrites
        {
            extension(Company)
            {
                public static Task Delete(Guid id) => Task.CompletedTask;
            }
        }
        public static class CompaniesPage
        {
            public static void Toast(string text) { }
            public static async Task Run(Guid id)
            {
        {{body}}
            }
        }
        """;

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new DeadCatchAnalyzer(), new DeadCatchCodeFixProvider(), "RASK298", source, Assemblies);

    [Fact]
    public async Task The_RASK298_fix_deletes_an_empty_catch_and_keeps_the_try_body_in_place()
    {
        var source = Source("""
                    try
                    {
                        await Company.Delete(id);
                        Toast("Deleted.");
                    }
                    catch (KeyNotFoundException)
                    {
                    }
            """);

        var fixed_ = await Fix(source);

        Assert.DoesNotContain("try", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("catch", fixed_, StringComparison.Ordinal);
        Assert.Contains("        await Company.Delete(id);\n        Toast(\"Deleted.\");", fixed_.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK298_fix_keeps_a_try_that_has_a_finally()
    {
        var source = Source("""
                    try
                    {
                        await Company.Delete(id);
                    }
                    catch (KeyNotFoundException)
                    {
                    }
                    finally
                    {
                        Toast("Done.");
                    }
            """);

        var fixed_ = await Fix(source);

        Assert.DoesNotContain("catch", fixed_, StringComparison.Ordinal);
        Assert.Contains("try", fixed_, StringComparison.Ordinal);
        Assert.Contains("finally", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("using Rask;")]
    [InlineData("")]
    public async Task The_RASK298_fix_catches_NotFound_where_the_catch_has_a_body(string usings)
    {
        var source = Source("""
                    try
                    {
                        await Company.Delete(id);
                    }
                    catch (KeyNotFoundException e)
                    {
                        Toast(e.Message);
                    }
            """, usings);

        var fixed_ = await Fix(source);

        Assert.DoesNotContain("KeyNotFoundException", fixed_, StringComparison.Ordinal);
        Assert.Contains("NotFound e)", fixed_, StringComparison.Ordinal);
        Assert.Contains("Toast(e.Message);", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK298_fix_deletes_every_empty_catch_with_Fix_all()
    {
        var source = Source("""
                    try { await Company.Delete(id); } catch (KeyNotFoundException) { }
                    Toast("Between.");
                    try { await Company.Delete(id); } catch (KeyNotFoundException) { }
            """);

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new DeadCatchAnalyzer(), new DeadCatchCodeFixProvider(), "RASK298", source, Assemblies);

        Assert.DoesNotContain("catch", fixed_, StringComparison.Ordinal);
        Assert.Equal(2, fixed_.Split("await Company.Delete(id);").Length - 1);
    }

    [Fact]
    public async Task The_RASK298_fix_is_not_offered_where_a_body_under_NotFound_would_be_unreachable()
    {
        var source = Source("""
                    try
                    {
                        await Company.Delete(id);
                    }
                    catch (KeyNotFoundException e)
                    {
                        Toast(e.Message);
                    }
                    catch (CompanyGone)
                    {
                        Toast("Gone.");
                    }
            """);

        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new DeadCatchAnalyzer(), new DeadCatchCodeFixProvider(), "RASK298", source, Assemblies);

        Assert.False(offered);
    }
}
