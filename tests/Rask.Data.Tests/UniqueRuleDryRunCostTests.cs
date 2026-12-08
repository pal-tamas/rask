using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>A pallet of crates, each crate's code unique across every pallet.</summary>
public sealed class Pallet : Aggregate<Guid>
{
    internal const string CodeTaken = "This crate code is on a pallet already.";

    private Pallet() { } // EF materialization

    public HasMany<PalletCrate> Crates { get; } = [];

    internal static Pallet Stacked() => new();

    public void Load(IReadOnlyList<string> codes) => Crates.Add(codes.Select(PalletCrate.Coded));
}

/// <summary>A crate on a pallet, known by its code.</summary>
public sealed class PalletCrate : Entity<Guid>
{
    private PalletCrate() { } // EF materialization

    public string Code { get; private set; } = "";

    internal static PalletCrate Coded(string code) => new() { Code = code };

    public static void Configure(EntityTypeBuilder<PalletCrate> builder) =>
        builder.HasIndex(c => c.Code).IsUnique(Pallet.CodeTaken);
}

/// <summary>
///     A dry run asks a unique rule of thousands of new rows a chunk of 2,000 at a time — not once per row — and still
///     tells the one row a stored row collides with, at its place.
/// </summary>
public sealed class UniqueRuleDryRunCostTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly SqlCommandLog _commands = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_dry_run_of_4001_new_rows_asks_their_unique_rule_in_three_queries()
    {
        await using var database = await Start();
        var pallet = Pallet.Stacked();
        await pallet.Save(cancellationToken: Token);
        _commands.Clear();

        var failures = await Pallet.DryRunLoad(pallet.Id, Codes(4001), Token);

        Assert.Empty(failures);
        Assert.Equal(3, _commands.Texts.Count(static t => t.Contains("\"code\" IN (", StringComparison.OrdinalIgnoreCase)));
        Assert.DoesNotContain(_commands.Texts, static t => t.Contains("\"code\" = @", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task The_one_new_row_whose_code_a_stored_crate_holds_is_told_at_its_place()
    {
        await using var database = await Start();
        var other = Pallet.Stacked();
        other.Load(["C-3500"]);
        await other.Save(cancellationToken: Token);
        var pallet = Pallet.Stacked();
        await pallet.Save(cancellationToken: Token);

        var failures = await Pallet.DryRunLoad(pallet.Id, Codes(4001), Token);

        var failure = Assert.Single(failures);
        Assert.Equal(Pallet.CodeTaken, failure.Message);
        Assert.Contains(failure.Fields, static f => f.StartsWith("Crates[3500]", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Two_new_rows_with_one_code_are_told_without_a_stored_row()
    {
        await using var database = await Start();
        var pallet = Pallet.Stacked();
        await pallet.Save(cancellationToken: Token);

        var failures = await Pallet.DryRunLoad(pallet.Id, ["C-1", "C-2", "C-1"], Token);

        var failure = Assert.Single(failures);
        Assert.Equal(Pallet.CodeTaken, failure.Message);
        Assert.Contains(failure.Fields, static f => f.StartsWith("Crates[2]", StringComparison.Ordinal));
    }

    private static List<string> Codes(int count) => [.. Enumerable.Range(0, count).Select(static i => $"C-{i}")];

    private Task<TestDatabase> Start() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString).AddInterceptors(_commands));
}
