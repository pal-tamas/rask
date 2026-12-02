namespace Rask.Data.Tests;

// A statement file and the lines read from it: each line an aggregate of its own, the file's dependents (DependentsTests).
public sealed class StatementFile : Aggregate<Guid>, IVersioned, IDeletable
{
    public const string HoldsFiled = "Lines of the file are filed: the file stays.";

    private StatementFile() { } // EF materialization

    public string Name { get; private set; } = "";

    public HasMany<StatementLine> Lines { get; } = [];

    public static StatementFile Named(string name) => new() { Id = Guid.CreateVersion7(), Name = name };

    protected override async IAsyncEnumerable<Problem> DeletionRules()
    {
        if (await Lines.Count(l => l.Filed) > 0)
        {
            yield return Problem.Whole(HoldsFiled);
        }
    }
}

// A line of a statement file: deleted with the file, unless it is locked.
public sealed class StatementLine : Aggregate<Guid>, IDeletable
{
    public const string Stays = "A locked line stays.";

    private StatementLine() { } // EF materialization

    public decimal Amount { get; private set; }

    public bool Filed { get; private set; }

    public bool Locked { get; private set; }

    public BelongsTo<StatementFile>? File { get; private set; }

    public HasMany<StatementNote> Notes { get; } = [];

    public static StatementLine Of(StatementFile file, decimal amount) => new() { Id = Guid.CreateVersion7(), Amount = amount, File = file };

    public void MarkFiled() => Filed = true;

    public void Lock() => Locked = true;

    protected override async IAsyncEnumerable<Problem> DeletionRules()
    {
        if (Locked)
        {
            yield return Problem.Whole(Stays);
        }
    }
}

// A note on a line: the line's dependent, deleted before the line is.
public sealed class StatementNote : Aggregate<Guid>, IDeletable
{
    public const string Kept = "A pinned note stays.";

    private StatementNote() { } // EF materialization

    public string Text { get; private set; } = "";

    public bool Pinned { get; private set; }

    public BelongsTo<StatementLine> Line { get; private set; }

    public static StatementNote On(StatementLine line, string text, bool pinned = false) =>
        new() { Id = Guid.CreateVersion7(), Text = text, Line = line, Pinned = pinned };

    protected override async IAsyncEnumerable<Problem> DeletionRules()
    {
        if (Pinned)
        {
            yield return Problem.Whole(Kept);
        }
    }
}

// A ledger whose many entries are deleted a batch to a transaction: an entry counts the deletes its rules are asked for.
public sealed class EntryBook : Aggregate<Guid>, IDeletable
{
    private EntryBook() { } // EF materialization

    public HasMany<BookEntry> Entries { get; } = [];

    public static EntryBook Open() => new() { Id = Guid.CreateVersion7() };
}

public sealed class BookEntry : Aggregate<Guid>, IDeletable
{
    public const string Interrupted = "The delete was interrupted.";

    private BookEntry() { } // EF materialization

    public BelongsTo<EntryBook> Ledger { get; private set; }

    // The entries a delete (not a dry run) has asked the rules of, and how many may go before the rest refuse: what
    // interrupts a delete between its batches.
    internal static HashSet<Guid> Deleting { get; } = [];

    internal static int? RefuseAfter { get; set; }

    public static BookEntry In(EntryBook ledger) => new() { Id = Guid.CreateVersion7(), Ledger = ledger };

    // Every time a delete asked, and whether it was only tried: what the test says when the batches do not behave.
    internal static List<bool> Asked { get; } = [];

    protected override async IAsyncEnumerable<Problem> DeletionRules()
    {
        Asked.Add(DryRun.IsRunning);
        if (DryRun.IsRunning)
        {
            yield break;
        }

        Deleting.Add(Id);
        if (Deleting.Count > RefuseAfter)
        {
            yield return Problem.Whole(Interrupted);
        }
    }
}

// A shop's batch and its items, scoped by the shop: what a dependents query reads under the tenant in flight.
public sealed class ShopBatch : Aggregate<Guid>, IDeletable, IBelongsTo<GuidShop>
{
    private ShopBatch() { } // EF materialization

    public HasMany<ShopBatchItem> Items { get; } = [];

    public static ShopBatch Open() => new() { Id = Guid.CreateVersion7() };
}

public sealed class ShopBatchItem : Aggregate<Guid>, IDeletable, IBelongsTo<GuidShop>
{
    private ShopBatchItem() { } // EF materialization

    public BelongsTo<ShopBatch> Batch { get; private set; }

    public static ShopBatchItem In(ShopBatch batch) => new() { Id = Guid.CreateVersion7(), Batch = batch };
}
