using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Testing.Database.Tests;

/// <summary>When a badge is held: from a moment, to the moment it is given back, or open.</summary>
public sealed partial record HoldPeriod(DateTime From, DateTime? To) : Range(From, To);

/// <summary>
///     A tenant's keeper of badges — TA's driver and its chips: a badge code is one keeper's at a time within the tenant,
///     a rule its child rows carry with no tenant column of their own (NoOverlapWithinRootTenantTests).
/// </summary>
public sealed class Keeper : Aggregate<Guid>, IBelongsTo<Ledger>
{
    private readonly List<KeeperBadge> _badges = [];

    private Keeper() { } // EF materialization

    public string Name { get; private set; } = "";

    public IReadOnlyList<KeeperBadge> Badges => _badges;

    public void Take(string code, DateTime from, DateTime? to, string note) =>
        _badges.Add(KeeperBadge.For(code, HoldPeriod.Create(from, to, nameof(Badges)), note));

    public void Annotate(string code, string note)
    {
        foreach (var badge in _badges.Where(b => string.Equals(b.Code, code, StringComparison.Ordinal)))
        {
            badge.Annotate(note);
        }
    }

    public static Task<Keeper> Open(string name) => Create<Keeper>(() => new Keeper { Name = name });
}

/// <summary>A badge a keeper holds for a while: a child of its keeper, its tenant the keeper's.</summary>
public sealed class KeeperBadge : Entity<Guid>
{
    private KeeperBadge() { } // EF materialization

    public string Code { get; private set; } = "";

    public HoldPeriod Period { get; private set; }

    public string Note { get; private set; } = "";

    internal static KeeperBadge For(string code, HoldPeriod period, string note) => new() { Code = code, Period = period, Note = note };

    internal void Annotate(string note) => Note = note;

    public static void Configure(EntityTypeBuilder<KeeperBadge> b) =>
        b.NoOverlap(badge => badge.Code, badge => badge.Period, held => $"{held.Code} is held already ({held.Note}).")
            .WithinRootTenant();
}
