using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

// RASK198 — a factory of an aggregate or an entity that leaves unset a member only it sets; conservative, so a body it
// cannot read is left alone.
public class FactoryUnsetMemberAnalyzerTests
{
    private static string Chip(string factory) => $$"""
        using Rask.Data;
        using Rask.Values;
        namespace Package;

        public sealed partial record ChipCode(string Value) : Text(Value, MaxLength: 20);
        public sealed partial record ChipValidity(string Value) : Text(Value, MaxLength: 20);

        public sealed class Stand : Aggregate<int>
        {
            public string Name { get; private set; }
        }

        public sealed class Chip : Aggregate<int>
        {
            public ChipCode Code { get; private set; }
            public ChipValidity Valid { get; private set; }
            public ChipValidity? Spare { get; private set; }
            public string Label { get; private set; } = "";
            public Stand Stand { get; private set; }

            private void Validate(ChipValidity valid) => Valid = valid;
            private void Check() => this.Validate(Valid);

            {{factory}}
        }

        public static class Elsewhere
        {
            public static void Keep(Chip chip) { }
        }
        """;

    [Theory]
    [InlineData("public static Chip For(ChipCode code, ChipValidity valid, Stand stand) { var chip = new Chip(); (chip.Code, chip.Valid, chip.Stand) = (code, valid, stand); return chip; }")]
    [InlineData("public static Chip For(ChipCode code, ChipValidity valid, Stand stand) { var chip = new Chip(); chip.Fill(code, valid, stand); return chip; } private void Fill(ChipCode code, ChipValidity valid, Stand stand) => (Code, this.Valid, Stand) = (code, valid, stand);")]
    public async Task Members_a_tuple_assignment_sets_are_set(string factory)
    {
        var source = Chip(factory);

        var found = await ModelStateAnalyzerHarness.RunAsync(new FactoryUnsetMemberAnalyzer(), source);

        Assert.Empty(found);
    }

    [Fact]
    public async Task A_factory_leaving_a_member_unset_is_RASK198()
    {
        var source = Chip("public static Chip For(ChipCode code) => new() { Code = code };");

        var found = await ModelStateAnalyzerHarness.RunAsync(new FactoryUnsetMemberAnalyzer(), source);

        var diagnostic = Assert.Single(found);
        Assert.Equal("RASK198", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal("Chip.For leaves Valid unset", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("public static Chip For(ChipCode code, ChipValidity valid) => new Chip { Code = code, Valid = valid };")]
    [InlineData("public static Chip For(ChipCode code, ChipValidity valid) { var chip = new Chip { Code = code }; chip.Valid = valid; return chip; }")]
    [InlineData("public static Chip For(ChipCode code, ChipValidity valid) { var chip = new Chip { Code = code }; chip.Validate(valid); return chip; }")]
    public async Task A_factory_setting_every_member_is_silent(string factory)
    {
        var found = await ModelStateAnalyzerHarness.RunAsync(new FactoryUnsetMemberAnalyzer(), Chip(factory));

        Assert.Empty(found);
    }

    [Theory]
    [InlineData("public static Chip For(ChipCode code) { var chip = new Chip { Code = code }; Elsewhere.Keep(chip); return chip; }")]
    [InlineData("public static Chip For(ChipCode code, bool b) => b ? new Chip { Code = code } : new Chip { Code = code };")]
    [InlineData("public static Chip For(ChipCode code) => Make(code);\n    private static Chip Make(ChipCode code) { var c = new Chip { Code = code }; Elsewhere.Keep(c); return c; }")]
    public async Task A_factory_it_cannot_read_is_left_alone(string factory)
    {
        var found = await ModelStateAnalyzerHarness.RunAsync(new FactoryUnsetMemberAnalyzer(), Chip(factory));

        Assert.Empty(found);
    }
}
