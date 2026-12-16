namespace Rask.Testing.Database.Tests;

/// <summary>A badge's code: what one keeper holds at a time within the tenant.</summary>
public sealed partial record BadgeCode(string Value) : Text(Value, MaxLength: 20);

/// <summary>
///     When a badge is held: from a moment, to the moment it is given back, or open — one keeper's at a time per code
///     within the tenant (<c>Exclusive&lt;BadgeCode, Ledger&gt;</c>), a rule its child rows carry with no tenant column of
///     their own (ExclusiveWithinRootTenantTests).
/// </summary>
public sealed partial record HoldPeriod(DateTime From, DateTime? To) : Range(From, To), Exclusive<BadgeCode, Ledger>;

/// <summary>A tenant's keeper of badges — TA's driver and its chips.</summary>
public sealed class Keeper : Aggregate<Guid>
{
    public BelongsTo<Ledger>? Tenant { get; }

    private readonly List<KeeperBadge> _badges = [];

    private Keeper() { } // EF materialization

    public string Name { get; private set; } = "";

    public IReadOnlyList<KeeperBadge> Badges => _badges;

    public void Take(string code, DateTime from, DateTime? to, string note) =>
        _badges.Add(KeeperBadge.For(BadgeCode.Create(code, nameof(Badges)), HoldPeriod.Create(from, to, nameof(Badges)), note));

    public void Annotate(string code, string note)
    {
        foreach (var badge in _badges.Where(b => string.Equals(b.Code.Value, code, StringComparison.Ordinal)))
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

    public BadgeCode Code { get; private set; }

    public HoldPeriod Period { get; private set; }

    public string Note { get; private set; } = "";

    internal static KeeperBadge For(BadgeCode code, HoldPeriod period, string note) => new() { Code = code, Period = period, Note = note };

    internal void Annotate(string note) => Note = note;
}

/// <summary>A dock of a quay: what one let holds at a time within the tenant.</summary>
public sealed partial record DockCode(string Value) : Text(Value, MaxLength: 20);

/// <summary>
///     The days a dock is let: whole days, its last day its own, so two lets sharing a day overlap
///     (<c>Exclusive&lt;DockCode, Ledger&gt;</c>, ExclusiveDaysTests).
/// </summary>
public sealed partial record LetDays : DateRange, Exclusive<DockCode, Ledger>;

/// <summary>A quay that lets its docks by the day: a root with no <c>[Title]</c> and no <c>Name</c>, named by its type.</summary>
public sealed class Quay : Aggregate<Guid>
{
    public BelongsTo<Ledger>? Tenant { get; }

    private readonly List<QuayLet> _lets = [];

    private Quay() { } // EF materialization

    public IReadOnlyList<QuayLet> Lets => _lets;

    public void Let(string dock, DateOnly from, DateOnly to) =>
        _lets.Add(QuayLet.For(DockCode.Create(dock, nameof(Lets)), LetDays.Create(from, to, nameof(Lets))));

    public static Task<Quay> Open() => Create<Quay>(() => new Quay());
}

/// <summary>A let of one dock for some days: a child of its quay, its tenant the quay's.</summary>
public sealed class QuayLet : Entity<Guid>
{
    private QuayLet() { } // EF materialization

    public DockCode Dock { get; private set; }

    public LetDays Days { get; private set; }

    internal static QuayLet For(DockCode dock, LetDays days) => new() { Dock = dock, Days = days };
}
