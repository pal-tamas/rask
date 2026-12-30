using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Testing.Database.Tests;

/// <summary>
///     A tenant's wharf: its name unique within the tenant, its operator a company of the tenant's — what only the store
///     refuses, which a form tells as the field is left (FormShowsStoreTests).
/// </summary>
public sealed partial class Wharf : Aggregate<Guid>, IBelongsTo<Ledger>
{
    public const string NameTaken = "Már van ilyen név.";

    public const string NoSuchOperator = "No such wharf operator.";

    private Wharf() { } // EF materialization

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public Guid? WharfOperatorId { get; private set; }

    public void Rename(string name) => Name = name;

    public void RunBy(Guid wharfOperatorId) => WharfOperatorId = wharfOperatorId;

    public static void Configure(EntityTypeBuilder<Wharf> b)
    {
        b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique().HasAnnotation("Rask:ViolationMessage", NameTaken);
        b.HasOne<WharfOperator>().WithMany().HasForeignKey(x => x.WharfOperatorId);
    }

    public static Task<Wharf> Build(string name) => Create<Wharf>(() => new Wharf { Name = name });
}

/// <summary>The operators who take turns at a wharf, each a company of the tenant's.</summary>
public sealed partial class WharfRota : Aggregate<Guid>, IBelongsTo<Ledger>
{
    public const string NoSuchTurn = "No such company in turn.";

    [Display(Name = "Company in turn")]
    public BelongsToMany<WharfOperator> Turns { get; } = [];

    public static Task<WharfRota> Create(CreateRequest r) => Create<WharfRota>(r);

    public void Update(UpdateRequest r) => base.Update(r);
}

/// <summary>A tenant's company that runs wharves.</summary>
public sealed class WharfOperator : Aggregate<Guid>, IBelongsTo<Ledger>
{
    private WharfOperator() { } // EF materialization

    public string Name { get; private set; } = "";

    internal static WharfOperator Named(string name) => new() { Name = name };
}
