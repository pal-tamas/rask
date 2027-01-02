using Microsoft.CodeAnalysis;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     A property's initializer is its column's default: a constant, a value object made of constants, or the clock is
///     registered for the model's build; C#'s own nothing registers nothing; anything else is RASK304 and no default.
/// </summary>
public sealed class InitializerDefaultTests
{
    private const string Usings = """
        using System;
        using System.Collections.Generic;
        using Rask;
        using Rask.Data;
        namespace Package;
        public sealed record YardCapacity(int Value)
        {
            public static YardCapacity Create(int value) => new(value);
        }
        public enum Kind { Open, Closed }

        """;

    private static GeneratorRun Run(string members) =>
        GeneratorHarness.Run(
            Usings + "public sealed class Yard : Aggregate<Guid>\n{\n    private Yard() { }\n" + members + "\n}\n",
            new ModelRegistryGenerator(), "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

    // What the entity asked of the conventions, or nothing when it asked nothing.
    private static string Conventions(GeneratorRun run) =>
        run.HasGeneratedSource("__RaskConventions") ? run.GeneratedSource("__RaskConventions") : "";

    [Theory]
    [InlineData("public YardCapacity Size { get; private set; } = YardCapacity.Create(10000);",
        "DeclareDefault(typeof(global::Package.Yard), \"Size\", static () => global::Package.YardCapacity.Create(@value: 10000));")]
    [InlineData("public YardCapacity Size { get; private set; } = new YardCapacity(2000);",
        "DeclareDefault(typeof(global::Package.Yard), \"Size\", static () => new global::Package.YardCapacity(@Value: 2000));")]
    [InlineData("public int Slots { get; private set; } = 12;", "DeclareDefault(typeof(global::Package.Yard), \"Slots\", static () => 12);")]
    [InlineData("public decimal Price { get; private set; } = 2.5m;", "DeclareDefault(typeof(global::Package.Yard), \"Price\", static () => 2.5m);")]
    [InlineData("public Kind Kind { get; private set; } = Kind.Closed;", "DeclareDefault(typeof(global::Package.Yard), \"Kind\", static () => (global::Package.Kind)(1));")]
    [InlineData("public bool Active { get; private set; } = true;", "DeclareDefault(typeof(global::Package.Yard), \"Active\", static () => true);")]
    [InlineData("public DateTime OpenedAt { get; private set; } = Clock.Now.UtcDateTime;", "DeclareClockDefault(typeof(global::Package.Yard), \"OpenedAt\", true);")]
    [InlineData("public DateTimeOffset CountedAt { get; private set; } = Clock.Now;", "DeclareClockDefault(typeof(global::Package.Yard), \"CountedAt\", false);")]
    public void An_initializer_the_database_can_make_is_registered_as_the_column_s_default(string member, string registered)
    {
        var run = Run(member);

        Assert.Contains(registered, Conventions(run), StringComparison.Ordinal);
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK304");
    }

    [Theory]
    [InlineData("public int Slots { get; private set; } = 0;")]
    [InlineData("public bool Sealed { get; private set; } = false;")]
    [InlineData("public string Name { get; private set; } = \"\";")]
    [InlineData("public string Note { get; private set; } = null!;")]
    [InlineData("public Kind Kind { get; private set; } = Kind.Open;")]
    [InlineData("public List<string> Tags { get; private set; } = [];")]
    [InlineData("public YardCapacity Size { get; private set; } = new(0);")]
    [InlineData("public YardCapacity Size { get; private set; } = YardCapacity.Create(0);")]
    public void C_sharp_s_own_nothing_registers_no_default_and_says_nothing(string member)
    {
        var run = Run(member);

        Assert.DoesNotContain("Default(typeof", Conventions(run), StringComparison.Ordinal);
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK304");
    }

    [Fact]
    public void An_initializer_only_C_sharp_can_make_is_RASK304_and_no_default()
    {
        var run = Run("public string Code { get; private set; } = Guid.NewGuid().ToString();");

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK304");
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Contains("'Guid.NewGuid().ToString()' is where Code starts in C# only", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain("DeclareDefault", Conventions(run), StringComparison.Ordinal);
    }
}
