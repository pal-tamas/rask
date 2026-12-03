using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Values;

namespace Rask.Data.Tests;

/// <summary>An aisle of one shop's, keyed by a typed id: what each shop files its stock in.</summary>
public readonly partial record struct AisleId(Guid Value);

/// <summary>A shop's own aisle.</summary>
public sealed class Aisle : Aggregate<AisleId>, IBelongsTo<GuidShop>
{
    private Aisle() { }

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public static Aisle Named(string name) => new() { Id = AisleId.Create(), Name = name };
}

/// <summary>A maker every shop may buy from: shared, and named by a shop's own choice of it.</summary>
public sealed class StockMaker : Aggregate<Guid>, ISharedBy<GuidShop>
{
    private StockMaker() { }

    public string Name { get; private set; } = "";

    public static StockMaker Named(string name) => new() { Id = Guid.NewGuid(), Name = name };
}

/// <summary>
///     Stock every shop shares — one row, its name everybody's — that each shop files in an aisle of its own and credits
///     to a maker of its own choice: two <c>BelongsToTenant</c> references, one to a shop's row, one to a shared row.
/// </summary>
public sealed partial class Stock : Aggregate<Guid>, ISharedBy<GuidShop>, IDeletable
{
    public const string Frozen = "Frozen stock stays where it is.";

    private Stock() { }

    public string Name { get; private set; } = "";

    public BelongsToTenant<Aisle>? Aisle { get; private set; }

    public BelongsToTenant<StockMaker>? Maker { get; private set; }

    public static Stock Named(string name) => new() { Id = Guid.NewGuid(), Name = name };

    public void Place(AisleId aisle) => Aisle = aisle;

    public void Unplace() => Aisle = null;

    public void Credit(Guid maker) => Maker = BelongsToTenant.Of<StockMaker, Guid>(maker);

    public void Rename(string name) => Name = name;

    public static void Configure(EntityTypeBuilder<Stock> b) => b.Operation(s => s.Credit, roles: "buyer");

    protected override async IAsyncEnumerable<Problem> Rules()
    {
        await Task.CompletedTask;
        if (Name == "frozen" && IsChanged(() => Aisle))
        {
            yield return Problem.Whole(Frozen);
        }
    }
}
