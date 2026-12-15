
namespace Rask.Data.Tests;

public readonly partial record struct HayLoadId(int Value);

// A load of hay brought in from a field, born through its factory's generated entry with a key the store makes — what a
// Db.Transaction around several writes calls first, and whose id the rows added after it need (DbTransactionJoinedWritesTests).
public sealed partial class HayLoad : Aggregate<HayLoadId>, IHasTimestamps, IVersioned, IDeletable
{
    private HayLoad() { } // EF materialization

    public string Field { get; private set; } = "";

    public int Bales { get; private set; }

    private static HayLoad Deliver(string meadow, int bales) => new() { Field = meadow, Bales = bales };

    public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<HayLoad> builder) =>
        builder.Property(h => h.Field).HasMaxLength(20);

    protected override async IAsyncEnumerable<Problem> Saving()
    {
        if (Bales is < 1 or > 100)
        {
            yield return Problem.At(Bales, "A load is 1 to 100 bales.");
        }
    }
}

// A bale of a load, tagged: the rows an app adds on its own context after the load's entry, or clears with DeleteWhere.
public sealed class HayBale : Aggregate<Guid>, IHasTimestamps, IVersioned, IDeletable
{
    private HayBale() { } // EF materialization

#pragma warning disable RASK269 // the rows an app adds by a hand-held id on its own context are what this shape tests
    public HayLoadId Load { get; private set; }
#pragma warning restore RASK269

    public string Tag { get; private set; } = "";

    public static HayBale Of(HayLoadId load, string tag) => new() { Load = load, Tag = tag };
}
