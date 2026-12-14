using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// A secret declared from <c>Rask.Values.Secret</c> — <c>record ApiKey(string Value) : Secret;</c>: its generated half
/// (made trimmed, an empty one refused, a password input for a form) and RASK129 for one that cannot be completed.
/// </summary>
public class SecretValueGeneratorTests
{
    private const string Usings = """
        using System;
        using Rask.Values;

        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(Usings + source, new SecretValueGenerator(), "Rask.Data");

    [Fact]
    public void A_secret_gets_its_making_its_checks_and_a_password_input_that_compile()
    {
        var run = Run("namespace Shop { public sealed partial record ApiKey(string Value) : Secret; }");

        var generated = run.GeneratedSource("Shop.ApiKey.Secret.g.cs");

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static ApiKey Create(string? value, string? field = null)", generated, StringComparison.Ordinal);
        Assert.Contains("public static bool TryCreate(string? value", generated, StringComparison.Ordinal);
        Assert.Contains("CreateOptional", generated, StringComparison.Ordinal);
        Assert.Contains("Input = global::Rask.Core.InputType.Password", generated, StringComparison.Ordinal);
        Assert.Contains("JsonConverter(typeof(global::Rask.Values.SecretJson<ApiKey>))", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("DebuggerDisplay", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_secret_in_the_global_namespace_is_generated_without_a_namespace()
    {
        var run = Run("public sealed partial record ApiKey(string Value) : Secret;");

        var generated = run.GeneratedSource("ApiKey.Secret.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("namespace ", generated, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public partial record ApiKey(string Value) : Secret;", "'sealed'")]
    [InlineData("public sealed record ApiKey(string Value) : Secret;", "'partial'")]
    [InlineData("public record ApiKey(string Value) : Secret;", "'sealed partial'")]
    [InlineData("public sealed partial record ApiKey(int Count) : Secret;", "'sealed partial, holding its one text as (string Value)'")]
    [InlineData("public record ApiKey(int Count) : Secret;", "'sealed partial, holding its one text as (string Value)'")]
    public void A_secret_that_cannot_be_completed_is_RASK129_and_gets_no_source(string declaration, string lacks)
    {
        var run = Run(declaration);

        var diagnostic = Assert.Single(run.Diagnostics, d => d.Id == "RASK129");

        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("'ApiKey' is declared from Rask.Values.Secret, so it must be " + lacks, diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(run.RunResult.Results.SelectMany(r => r.GeneratedSources), s => s.HintName.Contains("ApiKey", StringComparison.Ordinal));
    }

    [Fact]
    public void A_secret_nested_in_a_type_that_is_not_partial_is_RASK129()
    {
        var run = Run("public static class Keys { public sealed partial record ApiKey(string Value) : Secret; }");

        var diagnostic = Assert.Single(run.Diagnostics, d => d.Id == "RASK129");

        Assert.Contains("'Keys', which it is nested in", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("static partial class", "partial class Keys")]
    [InlineData("partial record", "partial record Keys")]
    [InlineData("partial struct", "partial struct Keys")]
    [InlineData("partial record struct", "partial record struct Keys")]
    public void A_secret_nested_in_partial_types_is_generated_inside_each_of_them(string container, string expected)
    {
        var run = Run("namespace Shop { public " + container + " Keys { public sealed partial record ApiKey(string Value) : Secret; } }");

        var generated = run.GeneratedSource("Shop.Keys.ApiKey.Secret.g.cs");

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(expected, generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_generic_secret_is_RASK129()
    {
        var run = Run("public sealed partial record ApiKey<T>(string Value) : Secret;");

        var diagnostic = Assert.Single(run.Diagnostics, d => d.Id == "RASK129");

        Assert.Contains("not generic", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_secret_declared_in_two_parts_is_generated_once()
    {
        var run = Run("""
            namespace Shop
            {
                public sealed partial record ApiKey(string Value) : Secret;
                public sealed partial record ApiKey { public int Extra => 1; }
            }
            """);

        Assert.Single(run.RunResult.Results.SelectMany(r => r.GeneratedSources), s => s.HintName.Contains("ApiKey", StringComparison.Ordinal));
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_record_that_is_no_secret_gets_nothing()
    {
        var run = Run("public sealed partial record Plate(string Value) : Text(Value, MaxLength: 10);");

        Assert.Empty(run.RunResult.Results.SelectMany(r => r.GeneratedSources));
    }
}
