namespace Rask.Testing.Database.Tests;

/// <summary>A badge's code: what one keeper holds at a time within the tenant.</summary>
public sealed partial record BadgeCode(string Value) : Text(Value, MaxLength: 20);

/// <summary>
///     When a badge is held: from a moment, to the moment it is given back, or open — one keeper's at a time per code
///     within the tenant (<c>IExclusive&lt;BadgeCode, Ledger&gt;</c>), a rule its child rows carry with no tenant column of
///     their own (ExclusiveWithinRootTenantTests).
/// </summary>
public sealed partial record HoldPeriod(DateTime From, DateTime? To) : Range(From, To), IExclusive<BadgeCode, Ledger>;

/// <summary>A tenant's keeper of badges — TA's driver and its chips.</summary>
public sealed class Keeper : Aggregate<Guid>, IBelongsTo<Ledger>
{
    private readonly List<KeeperBadge> _badges = [];

    private Keeper() { } // EF materialization

    public string Name { get; private set; } = "";

    public IReadOnlyList<KeeperBadge> Badges => _badges;

    public void Take(string code, DateTime from, DateTime? to, string note) =>
        _badges.Add(KeeperBadge.For(new BadgeCode(code), HoldPeriod.Create(from, to, nameof(Badges)), note));

    public void Annotate(string code, string note)
    {
        foreach (var badge in _badges.Where(b => string.Equals(b.Code.Value, code, StringComparison.Ordinal)))
        {
            badge.Annotate(note);
        }
    }

    private static Keeper Open(string name) => new() { Name = name };
}

/// <summary>A badge a keeper holds for a while: a child of its keeper, its tenant the keeper's.</summary>
public sealed class KeeperBadge : Entity<Guid>
{
    private KeeperBadge() { } // EF materialization

    public BadgeCode Code { get; private set; } = null!;

    public HoldPeriod Period { get; private set; } = null!;

    public string Note { get; private set; } = "";

    internal static KeeperBadge For(BadgeCode code, HoldPeriod period, string note) => new() { Code = code, Period = period, Note = note };

    internal void Annotate(string note) => Note = note;
}
