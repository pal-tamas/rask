using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

// A BelongsTo to an entity inside another aggregate (HeldEntryTests) — the Eszaf shape: a fill held by one gas-refund entry
// of a claim, the entry a child its claim holds, never an aggregate of its own.

/// <summary>A claim entry's key, a typed id over a <see cref="Guid" />.</summary>
public readonly partial record struct ClaimEntryId(Guid Value);

/// <summary>A tenant's claim: the aggregate holding its entries.</summary>
public sealed class ClaimFile : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private ClaimFile() { } // EF materialization

    public string Period { get; private set; } = "";

    public HasMany<ClaimEntry> Entries { get; } = [];

    public static ClaimFile For(string period) => new() { Id = Guid.CreateVersion7(), Period = period };

    public ClaimEntry Claim(decimal litres)
    {
        var entry = ClaimEntry.Of(litres);
        Entries.Add(entry);
        return entry;
    }

    public void Withdraw(ClaimEntryId entry) => Entries.RemoveAll(e => e.Id == entry);
}

/// <summary>One entry of a claim: a child, which a fill elsewhere may be held by.</summary>
public sealed class ClaimEntry : Entity<ClaimEntryId>
{
    public const string InUse = "A fill is held by the entry: it cannot be withdrawn.";

    private ClaimEntry() { } // EF materialization

    public decimal Litres { get; private set; }

    internal static ClaimEntry Of(decimal litres) => new() { Id = ClaimEntryId.Create(), Litres = litres };

    public static void Configure(EntityTypeBuilder<ClaimEntry> builder) => builder.WhenReferenced(InUse);
}

/// <summary>A tenant's fill, which a claim entry may hold: while held it changes nothing but its <c>HeldBy</c>.</summary>
public sealed class ClaimedFill : Aggregate<Guid>, IBelongsTo<GuidShop>, IVersioned
{
    public const string Kept = "A claim holds it: it cannot change.";

    private ClaimedFill() { } // EF materialization

    public decimal Litres { get; private set; }

    public BelongsTo<ClaimEntry>? HeldBy { get; private set; }

    public static ClaimedFill Of(decimal litres) => new() { Id = Guid.CreateVersion7(), Litres = litres };

    public void HoldFor(ClaimEntryId entry) => HeldBy = entry;

    public void Release() => HeldBy = null;

    public void Correct(decimal litres) => Litres = litres;

    protected override async IAsyncEnumerable<Problem> Rules()
    {
        if (!IsNew && HeldBy is not null && IsChanged(except: () => HeldBy))
        {
            yield return Problem.Whole(Kept);
        }
    }
}
