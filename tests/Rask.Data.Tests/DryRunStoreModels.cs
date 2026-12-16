using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>
///     A tenant's slipway: its name unique within the tenant, and of a company of the tenant's — what only the store
///     refuses, which a dry run tells (DryRunStoreTests).
/// </summary>
public sealed partial class Slipway : Aggregate<Guid>
{
    internal const string NameTaken = "Már van ilyen név.";

    internal const string InUse = "The slipway cannot be deleted: a hawser refers to it. Delete or change that hawser first.";

    private Slipway() { } // EF materialization

    public BelongsTo<GuidShop>? Tenant { get; }

    public string Name { get; private set; } = "";

    public Guid? RefCompanyId { get; private set; }

    public void Rename(string name) => Name = name;

    public void LetTo(Guid? refCompanyId) => RefCompanyId = refCompanyId;

    public static void Configure(EntityTypeBuilder<Slipway> b)
    {
        b.HasIndex(x => new { x.Tenant, x.Name }).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, NameTaken);
        b.HasOne<RefCompany>().WithMany().HasForeignKey(x => x.RefCompanyId);
    }

    public static Task<Slipway> Open(string name) => Create<Slipway>(() => new Slipway { Name = name });

    public new void Delete() => base.Delete();
}

/// <summary>A boat moored at a slipway, which keeps the slipway from being deleted.</summary>
public sealed class Hawser : Aggregate<Guid>
{
    public BelongsTo<GuidShop>? Tenant { get; }

    private Hawser() { } // EF materialization

    public Guid SlipwayId { get; private set; }

    internal static Hawser At(Guid slipway) => new() { SlipwayId = slipway };

    public static void Configure(EntityTypeBuilder<Hawser> b) =>
        b.HasOne<Slipway>().WithMany().HasForeignKey(x => x.SlipwayId).OnDelete(DeleteBehavior.Restrict);
}
