using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>A shipload of crates, each crate's code unique across every shipload.</summary>
public sealed class Shipload : Aggregate<Guid>
{
    internal const string CodeTaken = "This crate code is on a shipload already.";

    private Shipload() { } // EF materialization

    public HasMany<ShiploadCrate> Crates { get; } = [];

    internal static Shipload Stacked() => new();

    public void Load(IReadOnlyList<string> codes) => Crates.Add(codes.Select(ShiploadCrate.Coded));
}

/// <summary>A crate on a shipload, known by its code.</summary>
public sealed class ShiploadCrate : Entity<Guid>
{
    private ShiploadCrate() { } // EF materialization

    public string Code { get; private set; } = "";

    internal static ShiploadCrate Coded(string code) => new() { Code = code };

    public static void Configure(EntityTypeBuilder<ShiploadCrate> builder) =>
        builder.HasIndex(c => c.Code).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, Shipload.CodeTaken);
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
    public async Task A_dry_run_of_4002_new_rows_asks_their_unique_rule_in_three_queries()
    {
        await using var database = await Start();
        var shipload = Shipload.Stacked();
        await shipload.Save(cancellationToken: Token);
        _commands.Clear();

        // 4,002: a last chunk of one row would be a single-value equality, not a list.
        var failures = await Shipload.DryRunLoad(shipload.Id, Codes(4002), Token);

        Assert.Empty(failures);
        Assert.Equal(3, _commands.Texts.Count(static t => t.Contains("\"code\" IN (", StringComparison.OrdinalIgnoreCase)));
        Assert.DoesNotContain(_commands.Texts, static t => t.Contains("\"code\" = @", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task The_one_new_row_whose_code_a_stored_crate_holds_is_told_at_its_place()
    {
        await using var database = await Start();
        var other = Shipload.Stacked();
        other.Load(["C-3500"]);
        await other.Save(cancellationToken: Token);
        var shipload = Shipload.Stacked();
        await shipload.Save(cancellationToken: Token);

        var failures = await Shipload.DryRunLoad(shipload.Id, Codes(4001), Token);

        var failure = Assert.Single(failures);
        Assert.Equal(Shipload.CodeTaken, failure.Message);
        Assert.Contains(failure.Fields, static f => f.StartsWith("Crates[3500]", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Two_new_rows_with_one_code_are_told_under_the_later_without_a_stored_row()
    {
        await using var database = await Start();
        var shipload = Shipload.Stacked();
        await shipload.Save(cancellationToken: Token);

        var failures = await Shipload.DryRunLoad(shipload.Id, ["C-1", "C-2", "C-1"], Token);

        var failure = Assert.Single(failures);
        Assert.Equal(Shipload.CodeTaken, failure.Message);

        // The later of the two on the form — the one entered second — whatever order the tracker lists them in.
        Assert.Equal(["Crates[2].Code"], failure.Fields);
    }

    private static List<string> Codes(int count) => [.. Enumerable.Range(0, count).Select(static i => $"C-{i}")];

    private Task<TestDatabase> Start() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString).AddInterceptors(_commands));
}
