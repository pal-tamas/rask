using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK303: a <c>b.Default(…)</c> line the property's initializer says now, and a <c>WhenReferenced</c> or
///     <c>WhenMissing</c> Rask says itself — read off the syntax, since neither binds any more.
/// </summary>
public sealed class RetiredConfigureLineAnalyzerTests
{
    // What an app sees on such a line until the fix runs: the method is gone, or another of its name takes other arguments.
    private static readonly string[] Unbound = ["CS1061", "CS1501"];

    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string configure) =>
        ModelStateAnalyzerHarness.RunAsync(new RetiredConfigureLineAnalyzer(), $$"""
            using System;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask;
            using Rask.Data;
            namespace Fuel;
            public sealed class Station : Aggregate<Guid>
            {
                private Station() { }
            }
            public sealed class Tank : Aggregate<Guid>
            {
                private Tank() { }
                public int Limit { get; private set; }
                public DateTime OpenedAt { get; private set; }
                public bool Closed { get; private set; }
                public string Code { get; private set; } = "";
                public References<Station>? Station { get; private set; }
                public static void Configure(EntityTypeBuilder<Tank> b)
                {
                    {{configure}}
                }
            }
            """,
            unbound: Unbound);

    [Theory]
    [InlineData("b.Default(x => x.Limit, 10000);", "10000")]
    [InlineData("b.Default(x => x.OpenedAt, () => Clock.Now.UtcDateTime);", "Clock.Now.UtcDateTime")]
    [InlineData("b.Default(x => x.OpenedAt, () => Clock.Now);", "Clock.Now.UtcDateTime")]
    public async Task A_default_line_is_RASK303_carrying_the_initializer(string configure, string initializer)
    {
        var diagnostic = Assert.Single(await Analyzed(configure));

        Assert.Equal("RASK303", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal(initializer, diagnostic.Properties[RetiredConfigureLineAnalyzer.InitializerProperty]);
    }

    [Theory]
    [InlineData("b.WhenReferenced(\"The tank is in use.\");")]
    [InlineData("b.WhenMissing(\"No such tank.\");")]
    [InlineData("b.Reference(x => x.Station).WhenMissing(\"No such station.\");")]
    public async Task A_sentence_line_is_RASK303_with_nothing_to_carry(string configure)
    {
        var diagnostic = Assert.Single(await Analyzed(configure));

        Assert.Equal("RASK303", diagnostic.Id);
        Assert.False(diagnostic.Properties.ContainsKey(RetiredConfigureLineAnalyzer.InitializerProperty));
    }

    [Theory]
    [InlineData("b.Default(x => x.Limit, 0);")]
    [InlineData("b.Default(x => x.Closed, false);")]
    [InlineData("b.Default(x => x.Closed, default);")]
    [InlineData("b.Default(x => x.Code, 5);")]
    public async Task A_default_the_property_cannot_or_need_not_start_from_is_RASK303_with_no_initializer(string configure)
    {
        var diagnostic = Assert.Single(await Analyzed(configure));

        Assert.Equal("RASK303", diagnostic.Id);
        Assert.False(diagnostic.Properties.ContainsKey(RetiredConfigureLineAnalyzer.InitializerProperty));
    }

    [Theory]
    [InlineData("b.Property(x => x.Limit).HasDefaultValueSql(\"1\");")]
    [InlineData("var limit = Math.Max(1, 2);")]
    public async Task Any_other_line_is_left_alone(string configure)
    {
        var diagnostics = await Analyzed(configure);

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK303");
    }
}
