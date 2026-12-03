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

// A bank file and its entries, each entry an aggregate of its own with lines and marks: every rule of the entries and the
// marks is a Problem.When(…), so the file's delete asks all of them in one query (DependentsTests).
public sealed class BankFile : Aggregate<Guid>, IDeletable
{
    private BankFile() { } // EF materialization

    public HasMany<BankEntry> Entries { get; } = [];

    public static BankFile Open() => new() { Id = Guid.CreateVersion7() };
}

// A claim that holds entries: an entry it holds may not go.
public sealed class BankClaim : Aggregate<Guid>, IDeletable
{
    private BankClaim() { } // EF materialization

    public static BankClaim Open() => new() { Id = Guid.CreateVersion7() };
}

public sealed class BankEntry : Aggregate<Guid>, IDeletable
{
    public const string Held = "A claim holds the entry: it stays.";

    private BankEntry() { } // EF materialization

    public BelongsTo<BankFile>? File { get; private set; }

    public BelongsTo<BankClaim>? HeldBy { get; private set; }

    public HasMany<BankLine> Lines { get; } = [];

    public HasMany<BankMark> Marks { get; } = [];

    public static BankEntry In(BankFile file, int lines = 0)
    {
        var entry = new BankEntry { Id = Guid.CreateVersion7(), File = file };
        for (var i = 0; i < lines; i++)
        {
            entry.Lines.Add(BankLine.Of(i + 1));
        }

        return entry;
    }

    public void HoldFor(BankClaim claim) => HeldBy = claim;

    protected override async IAsyncEnumerable<Problem> DeletionRules()
    {
        yield return Problem.When(() => HeldBy != null, Held);
    }
}

public sealed class BankLine : Entity<Guid>
{
    private BankLine() { } // EF materialization

    public int Amount { get; private set; }

    public static BankLine Of(int amount) => new() { Id = Guid.CreateVersion7(), Amount = amount };
}

// A mark on an entry: the entry's dependent, and so the file's too, through it.
public sealed class BankMark : Aggregate<Guid>, IDeletable
{
    public const string Kept = "A pinned mark stays.";

    public const string Flagged = "A flagged mark stays.";

    private BankMark() { } // EF materialization

    public bool Pinned { get; private set; }

    public int Flags { get; private set; }

    public BelongsTo<BankEntry> Entry { get; private set; }

    public static BankMark On(BankEntry entry, bool pinned = false, int flags = 0) =>
        new() { Id = Guid.CreateVersion7(), Entry = entry, Pinned = pinned, Flags = flags };

    protected override async IAsyncEnumerable<Problem> DeletionRules()
    {
        yield return Problem.When(() => Pinned, Kept);
        yield return Problem.When(() => Flags > 0, Flagged);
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
