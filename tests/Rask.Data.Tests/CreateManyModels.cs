using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>A coracle's number, one of its kind: a taken one is refused by the store's index, in its own words.</summary>
public sealed partial record CoracleNumber(string Value) : Text(Value, MaxLength: 8), Unique
{
    public const string TooLong = "CoracleNumber must be at most 8 characters.";
}

/// <summary>What a coracle's opener raises.</summary>
public sealed record CoracleLaunched(string Number) : IEvent;

/// <summary>A dock's name for the tests' own bookkeeping: what the openers did, in order.</summary>
public sealed class CoracleLog
{
    private static readonly AsyncLocal<CoracleLog?> Open = new();

    public List<string> Said { get; } = [];

    /// <summary>The log of this test's flow.</summary>
    public static CoracleLog Current => Open.Value ??= new CoracleLog();

    /// <summary>Starts one for the test. Not async, so it holds for its caller.</summary>
    public static CoracleLog Start() => Open.Value = new CoracleLog();
}

/// <summary>A line of a loader's file: a draft of the app's own.</summary>
public sealed record CoracleLine(string Number, int Seats, IEnumerable<CushionRow>? Cushions = null);

/// <summary>A line a hand-built opener takes: nothing maps it.</summary>
public sealed record CoracleSketch(string Text, int Seats);

// Many of one aggregate at once (CreateManyTests): the generated request with a before, a draft of the app's own with an
// awaited one, a hand-built opener that does something once it is saved, one that takes a lock, and one with a second
// parameter it may be called without. The store makes its key.
public sealed partial class Coracle : Aggregate<int>
{
    public const string TooManySeats = "A coracle seats at most six.";

    private Coracle() { } // EF materialization

    public CoracleNumber Number { get; private set; }

    public int Seats { get; private set; }

    public string? Painted { get; private set; }

    public HasMany<Cushion> Cushions { get; } = [];

    public static Task<Coracle> Create(CreateRequest r) => Create<Coracle>(r, before: p => p.Launch("request"));

    public static Task<Coracle> Create(CoracleLine l) => Create<Coracle>(l, before: async p =>
    {
        CoracleLog.Current.Said.Add("in " + l.Number);
        await Task.Yield();
        p.Launch("line");
        CoracleLog.Current.Said.Add("out " + l.Number);
    });

    public static async Task<Coracle> Draw(CoracleSketch sketch)
    {
        var coracle = await Create<Coracle>(async () =>
        {
            await Task.Yield();
            return new Coracle { Number = CoracleNumber.Create(sketch.Text, "Number"), Seats = sketch.Seats };
        });
        CoracleLog.Current.Said.Add($"{coracle.Number} is {(coracle.Id > 0 ? "saved" : "not saved")}");
        return coracle;
    }

    public static async Task<Coracle> Moor(CoracleLine l, string paint = "green")
    {
        await using var turn = await Db.Lock("coracle-mooring");
        return await Create<Coracle>(l, p => p.Painted = paint);
    }

    // Finds what is there already, and makes only what is not.
    public static async Task<Coracle> Fetch(CoracleLine l) =>
        await FindOrDefaultBy(l.Number) ?? await Create<Coracle>(l);

    // Refuses its own way: a step's precondition, not something wrong with a field.
    public static Task<Coracle> Commission(CoracleLine l) => Create<Coracle>(l, before: _ =>
        Conflict.When(l.Seats == 0, "Nobody can sit in it."));

    public void Paint(string colour) => Painted = colour;

    private static async Task<Coracle?> FindOrDefaultBy(string number) =>
        (await Coracle.Where(c => c.Number == CoracleNumber.Create(number, "Number"))).FirstOrDefault() is { } found ? await Coracle.Find(found.Id) : null;

    private void Launch(string by)
    {
        Painted = by;
        Raise(new CoracleLaunched(Number.Value));
    }

    protected override async IAsyncEnumerable<Problem> Saving()
    {
        if (Seats > 6)
        {
            yield return Problem.At(Seats, TooManySeats);
        }
    }
}

public sealed class Cushion : Entity<int>
{
    private Cushion() { } // EF materialization

    public string Colour { get; private set; } = "";

    public static void Configure(EntityTypeBuilder<Cushion> builder) => builder.Property(c => c.Colour).HasMaxLength(5);
}

/// <summary>The name a coracle is christened with: an aggregate of its own.</summary>
public sealed partial class CoracleName : Aggregate<Guid>
{
    private CoracleName() { } // EF materialization

    public string Said { get; private set; } = "";

    public static Task<CoracleName> Create(string said) => Create<CoracleName>(() => new CoracleName { Said = said });
}

/// <summary>What a hangar is asked with.</summary>
public sealed record HangarLine(string Name, int? Depth);

// A tenant's own, its create guarded, and one that writes its own create of a list.
public sealed partial class Hangar : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Hangar() { } // EF materialization

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public int Depth { get; private set; }

    [Authorize(Roles = "Harbourmaster")]
    public static Task<Hangar> Create(HangarLine l) => Create<Hangar>(l);

    // One hangar of several lines: what a list of them means here, so no other meaning is generated beside it.
    public static Task<Hangar> Join(HangarLine l) => Create<Hangar>(l);

    public static Task<Hangar> Join(IEnumerable<HangarLine> lines) =>
        Create<Hangar>(() => new Hangar { Name = string.Join('+', lines.Select(static l => l.Name)), Depth = lines.Sum(static l => l.Depth ?? 0) });
}
