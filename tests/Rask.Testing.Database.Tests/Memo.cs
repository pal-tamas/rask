namespace Rask.Testing.Database.Tests;

// The aggregate FormShowsTests fills a generated form of, and makes as the app makes one: through its generated entry.

/// <summary>A decimal with a least below one step of its scale.</summary>
public sealed partial record Litres(decimal Value) : Number(Value, Min: 0.005m, Scale: 2);

/// <summary>A line of a memo: how much, at most a hundred.</summary>
public sealed record MemoLineSpec(Litres Quantity);

/// <summary>
///     A partial aggregate, so its private factory has a generated entry beside it and a form of its own
///     (<c>MemoWriteInput</c>) that Test.FormShows fills in.
/// </summary>
public sealed partial class Memo : Aggregate<Guid>, IVersioned
{
    public const string NeedsATitle = "A memo needs a title.";
    public const string TooMuch = "At most a hundred litres a line.";
    public const string CannotGrow = "A memo's litres only go down.";

    private Memo() { } // EF materialization

    public string Title { get; private set; } = "";

    public decimal Litres { get; private set; }

    private static Memo Write(string title, IReadOnlyList<MemoLineSpec> lines)
    {
        Refuse.When(string.IsNullOrWhiteSpace(title), () => title, NeedsATitle);
        for (var i = 0; i < lines.Count; i++)
        {
            Refuse.When(lines[i].Quantity.Value > 100m, () => lines[i].Quantity, TooMuch);
        }

        return new Memo { Id = Guid.CreateVersion7(), Title = title, Litres = lines.Sum(static l => l.Quantity.Value) };
    }

    /// <summary>Changes the title and the litres, which may only shrink: an operation whose form starts from what is stored.</summary>
    public void Amend(string title, decimal litres)
    {
        Refuse.When(string.IsNullOrWhiteSpace(title), () => title, NeedsATitle);
        Refuse.When(litres > Litres, () => litres, CannotGrow);
        Title = title;
        Litres = litres;
    }
}
