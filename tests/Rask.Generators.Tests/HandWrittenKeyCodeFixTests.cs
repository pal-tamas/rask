using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK239 quick-fix: a key written by hand is deleted, as Rask gives it where the entity is constructed.</summary>
public class HandWrittenKeyCodeFixTests
{
    private static string Source(string member) => $$"""
        using System;
        using Rask;
        using Rask.Data;
        namespace Shop;
        public readonly partial record struct OrderId(Guid Value);
        public sealed class Order : Aggregate<OrderId>
        {
            public string Reference { get; private set; } = "";
            {{member}}
        }
        """;

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(
            new HandWrittenKeyAnalyzer(), new HandWrittenKeyCodeFixProvider(), "RASK239", source, "Rask.Data", "Rask.Cqrs", "Rask.Wire");

    [Theory]
    [InlineData("public static Order Place(string r) => new() { Id = new OrderId(Uuid.Create()), Reference = r };", "new() { Reference = r }")]
    [InlineData("public static Order Place() => new() { Id = new OrderId(Guid.NewGuid()) };", "=> new();")]
    [InlineData("public static Order Place() => new Order { Id = new OrderId(Guid.NewGuid()) };", "=> new Order();")]
    [InlineData("public Order() { Id = new OrderId(Guid.NewGuid()); }", "public Order() { }")]
    public async Task The_RASK239_fix_deletes_the_key_from_an_initializer_or_a_body(string written, string expected)
    {
        var source = Source(written);

        var fixed_ = await Fix(source);

        Assert.Contains(expected, fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Id = ", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_deletes_every_hand_written_key_of_the_document()
    {
        var source = Source("""
            public static Order Place(string r) => new() { Id = new OrderId(Guid.NewGuid()), Reference = r };
            public static Order Again(string r) => new() { Reference = r, Id = new OrderId(Guid.NewGuid()) };
            """);

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new HandWrittenKeyAnalyzer(), new HandWrittenKeyCodeFixProvider(), "RASK239", source, "Rask.Data", "Rask.Cqrs", "Rask.Wire");

        Assert.DoesNotContain("Id = ", fixed_, StringComparison.Ordinal);
        Assert.Contains("Reference = r", fixed_, StringComparison.Ordinal);
    }
}
