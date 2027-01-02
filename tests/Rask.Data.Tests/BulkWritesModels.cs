using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

// A firkin on a shelf, labelled once: what the writes over many rows load, stamp, match and import (BulkWritesTests).
public sealed class Firkin : Aggregate<int>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    public const string Negative = "A firkin cannot hold fewer than none.";

    private Firkin() { } // EF materialization

    public string Shelf { get; private set; } = "";

    public string Label { get; private set; } = "";

    public int Units { get; private set; }

    public static Firkin On(string shelf, string label, int count) => new() { Shelf = shelf, Label = label, Units = count };

    public void Restock(int count) => Units = count;

    public void MoveTo(string shelf) => Shelf = shelf;

    protected override async IAsyncEnumerable<Problem> Saving()
    {
        if (Units < 0)
        {
            yield return Problem.At(Units, Negative);
        }
    }

    public new void Delete() => base.Delete();
}

// A tun: a firkin with no rule of its own, so a set statement may change it (ExecuteUpdate refuses a ruled aggregate).
public sealed class Tun : Aggregate<int>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    private Tun() { } // EF materialization

    public string Shelf { get; private set; } = "";

    public int Units { get; private set; }

    public static Tun On(string shelf, int units) => new() { Shelf = shelf, Units = units };

    public new void Delete() => base.Delete();
}

// A pin whose only rule is about a change of a stored one: a set statement would write past it too.
public sealed class Pin : Aggregate<int>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    public const string Sealed = "A tapped pin keeps its shelf.";

    private Pin() { } // EF materialization

    public string Shelf { get; private set; } = "";

    public bool Tapped { get; private set; }

    public static Pin On(string shelf, bool tapped) => new() { Shelf = shelf, Tapped = tapped };

    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)
    {
        if (Tapped && changed.Has(() => Shelf))
        {
            yield return Problem.At(Shelf, Sealed);
        }
    }

    public new void Delete() => base.Delete();
}

// A slip filed into a ledger period: a closed period keeps its slips, whatever writes them.
public sealed class FirkinSlip : Aggregate<Guid>
{
    private FirkinSlip() { } // EF materialization

#pragma warning disable RASK269 // a set write moving a hand-held parent key under a lock is what this shape tests
    public TallyPeriodId Period { get; private set; }
#pragma warning restore RASK269

    public string Text { get; private set; } = "";

    public static FirkinSlip Into(TallyPeriodId period, string text) => new() { Period = period, Text = text };

    public static void Configure(EntityTypeBuilder<FirkinSlip> builder) =>
        builder.LockedBy(s => s.Period, (TallyPeriod p) => p.Closed, TallyNote.PeriodClosed);

    public new void Delete() => base.Delete();
}

// A line a firkin import reads: a label, a shelf and a count, as a file gives them.
public sealed record FirkinLine(string Shelf, string Label, int Count);

// A keg, labelled once and coded once, each behind a unique index with a message: what FindOrCreate races for.
public sealed class Keg : Aggregate<int>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    public const string LabelTaken = "That label is taken.";
    public const string CodeTaken = "That code is taken.";

    private Keg() { } // EF materialization

    public string Label { get; private set; } = "";

    public string Code { get; private set; } = "";

    public static Keg Labelled(string label, string code) => new() { Label = label, Code = code };

    public static void Configure(EntityTypeBuilder<Keg> builder)
    {
        builder.HasIndex(k => k.Label).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, LabelTaken);
        builder.HasIndex(k => k.Code).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, CodeTaken);
    }

    public new void Delete() => base.Delete();
}

// A bung behind a unique index with no message, whose refusal stays the provider's own error.
public sealed class Bung : Aggregate<int>
{
    private Bung() { } // EF materialization

    public string Label { get; private set; } = "";

    public string Maker { get; private set; } = "";

    public static Bung Labelled(string label, string maker) => new() { Label = label, Maker = maker };

    public static void Configure(EntityTypeBuilder<Bung> builder) => builder.HasIndex(b => b.Label).IsUnique();

    public new void Delete() => base.Delete();
}
