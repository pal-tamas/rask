using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Values;

namespace Rask.Data.Tests;

// An accounting period as Eszaf keeps one: closed once, kept once closed, soft-deleted (StaleRefusalTests). Two screens
// read at the same version both press Close; the second is answered by the step itself on the fresh period.
public sealed partial class Fiscal : Aggregate<Guid>, IVersioned, ISoftDeletes
{
    private Fiscal() { } // EF materialization

    [Required, StringLength(20)]
    public string Name { get; private set; } = "";

    public bool Closed { get; private set; }

    public void Close()
    {
        if (Closed)
        {
            throw new AlreadyClosed("This period is already closed.");
        }

        Closed = true;
    }

    public int Budget { get; private set; }

    public void Rename(string name) => Name = name;

    public void Plan(int budget) => Budget = budget;

    // A rule of the save, not of the step: a closed period's budget stays small.
    protected override async IAsyncEnumerable<Problem> Saving()
    {
        if (Closed && Budget > 100)
        {
            yield return Problem.At(Budget, "A closed period takes at most 100.");
        }
    }

    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        if (Closed)
        {
            yield return Problem.Whole("A closed period is kept.");
        }
    }

    public static void Configure(EntityTypeBuilder<Fiscal> b) => b.Operation(nameof(Open));

    public static Task<Fiscal> Open(string name) => Create<Fiscal>(() => new Fiscal { Name = name });

    // The tests' own way to a stored period.
    internal static Fiscal Opened(string name) => new() { Name = name };

    public new void Delete() => base.Delete();
}

// The same period with no Version: its entries take none, and a stale screen is nothing they can tell.
public sealed partial class Tally : Aggregate<Guid>
{
    private Tally() { } // EF materialization

    public bool Closed { get; private set; }

    public void Close()
    {
        if (Closed)
        {
            throw new AlreadyClosed("This tally is already closed.");
        }

        Closed = true;
    }

    internal static Tally Opened() => new();
}

// A step's own refusal: the period, or the tally, is closed already.
public sealed class AlreadyClosed(string sentence) : Conflict
{
    public override string Sentence => sentence;
}
