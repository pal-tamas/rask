using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK207: a retired form trait taken off an aggregate, the edit kept as IUpdatable.</summary>
public class RetiredFormTraitCodeFixTests
{
    private static string Source(string traits) => $$"""
        using System;
        using Rask.Data;
        namespace Shop;
        public sealed class Supply : Aggregate<Guid>{{traits}}
        {
            public string Note { get; private set; } = "";
        }
        """;

    [Fact]
    public async Task IHasForm_becomes_IUpdatable_in_its_place()
    {
        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredFormTraitAnalyzer(), new RetiredFormTraitCodeFixProvider(), "RASK207", Source(", IVersioned, IHasForm, IDeletable"), "Rask.Data");

        Assert.Contains("public sealed class Supply : Aggregate<Guid>, IVersioned, IUpdatable, IDeletable", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IHasCreateForm_is_taken_off_with_its_comma()
    {
        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredFormTraitAnalyzer(), new RetiredFormTraitCodeFixProvider(), "RASK207", Source(", IVersioned, IHasCreateForm"), "Rask.Data");

        Assert.Contains("public sealed class Supply : Aggregate<Guid>, IVersioned\n", fixed_.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Fact]
    public async Task IHasUpdateForm_beside_IUpdatable_is_only_taken_off()
    {
        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredFormTraitAnalyzer(), new RetiredFormTraitCodeFixProvider(), "RASK207", Source(", IUpdatable, IHasUpdateForm"), "Rask.Data");

        Assert.Contains("public sealed class Supply : Aggregate<Guid>, IUpdatable\n", fixed_.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);
    }
}
