using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>A berth: what the barges, tugs, cranes and docks below name.</summary>
public sealed class CdBerth : Aggregate<Guid>
{
    private CdBerth() { } // EF materialization

    public string Name { get; private set; } = "";

    public static CdBerth Named(string name) => new() { Name = name };

    public new void Delete() => base.Delete();
}

/// <summary>A barge moored at a berth or none: its berth's delete clears it.</summary>
public sealed class CdBarge : Aggregate<Guid>
{
    private CdBarge() { } // EF materialization

    public string Name { get; private set; } = "";

    public BelongsTo<CdBerth>? MooredAt { get; private set; }

    // How often Updating(changed) was told the berth changed: a cleared barge is asked as an update is.
    internal static int UpdatingAsked { get; set; }

    public static CdBarge At(string name, CdBerth berth) => new() { Name = name, MooredAt = berth };

    public static void Configure(EntityTypeBuilder<CdBarge> b) => b.Reference(x => x.MooredAt).ClearsOnDelete();

    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)
    {
        if (changed.Has(() => MooredAt))
        {
            UpdatingAsked++;
        }

        yield break;
    }

    public new void Delete() => base.Delete();
}

/// <summary>A tug, its lines tied to a berth or none: the berth's delete clears a line, and the tug raises its update.</summary>
public sealed class CdTug : Aggregate<Guid>
{
    private readonly List<CdTugLine> _lines = [];

    private CdTug() { } // EF materialization

    public string Name { get; private set; } = "";

    public IReadOnlyCollection<CdTugLine> Lines => _lines;

    public static CdTug TiedTo(string name, CdBerth berth, int lines)
    {
        var tug = new CdTug { Name = name };
        for (var i = 0; i < lines; i++)
        {
            tug._lines.Add(CdTugLine.To(berth));
        }

        return tug;
    }

    public new void Delete() => base.Delete();
}

/// <summary>A tug's line.</summary>
public sealed class CdTugLine : Entity<Guid>
{
    private CdTugLine() { } // EF materialization

    public BelongsTo<CdBerth>? TiedTo { get; private set; }

    internal static CdTugLine To(CdBerth berth) => new() { TiedTo = berth };

    public static void Configure(EntityTypeBuilder<CdTugLine> b) => b.Reference(x => x.TiedTo).ClearsOnDelete();
}

/// <summary>A crane standing at a berth or none, saying nothing of a delete: the berth stays while it stands there.</summary>
public sealed class CdCrane : Aggregate<Guid>
{
    private CdCrane() { } // EF materialization

    public BelongsTo<CdBerth>? StandsAt { get; private set; }

    public static CdCrane At(CdBerth berth) => new() { StandsAt = berth };

    public new void Delete() => base.Delete();
}

/// <summary>A dock that always belongs to one berth: required, so the berth stays while it is there.</summary>
public sealed class CdDock : Aggregate<Guid>
{
    private CdDock() { } // EF materialization

    public BelongsTo<CdBerth> Berth { get; private set; }

    public static CdDock Of(CdBerth berth) => new() { Berth = berth };

    public new void Delete() => base.Delete();
}

/// <summary>A harbour every tenant shares: no tenant's row of its own.</summary>
public sealed class CdHarbour : Aggregate<Guid>
{
    private CdHarbour() { } // EF materialization

    public string Name { get; private set; } = "";

    public static CdHarbour Named(string name) => new() { Name = name };

    public new void Delete() => base.Delete();
}

/// <summary>A tenant's skiff, kept at a shared harbour or none: the harbour's delete clears it — the tenant's own only.</summary>
public sealed class CdSkiff : Aggregate<Guid>
{
    public BelongsTo<GuidShop>? Tenant { get; }

    private CdSkiff() { } // EF materialization

    public BelongsTo<CdHarbour>? KeptAt { get; private set; }

    public static CdSkiff At(CdHarbour harbour) => new() { KeptAt = harbour };

    public void Leave() => KeptAt = null;

    public static void Configure(EntityTypeBuilder<CdSkiff> b) => b.Reference(x => x.KeptAt).ClearsOnDelete();

    public new void Delete() => base.Delete();
}

/// <summary>A bollard holding a tug's line or none, saying nothing of a delete: the tug — and its line — stays while it holds it.</summary>
public sealed class CdBollard : Aggregate<Guid>
{
    private CdBollard() { } // EF materialization

    public BelongsTo<CdTugLine>? Holds { get; private set; }

    public static CdBollard Holding(CdTugLine line) => new() { Holds = line };

    public new void Delete() => base.Delete();
}

/// <summary>A cleat that always belongs to one tug's line: required, so the tug stays while it is there.</summary>
public sealed class CdCleat : Aggregate<Guid>
{
    private CdCleat() { } // EF materialization

    public BelongsTo<CdTugLine> Line { get; private set; }

    public static CdCleat On(CdTugLine line) => new() { Line = line };

    public new void Delete() => base.Delete();
}
