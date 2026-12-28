namespace Rask.Testing.Database.Tests;

// The aggregate FormShowsTests fills a form over the generated request of, and makes as the app makes one: through its generated entry.

/// <summary>A decimal with a least below one step of its scale.</summary>
public sealed partial record Litres(decimal Value) : Number(Value, Min: 0.005m, Scale: 2);

/// <summary>A line of a memo: how much, at most a hundred.</summary>
public sealed record MemoLineSpec(Litres Quantity);

/// <summary>
///     An aggregate whose factory has a generated entry beside it and a request of its own
///     (<c>Memo.CreateRequest</c>) that Test.FormShows fills in.
/// </summary>
public sealed partial class Memo : Aggregate<Guid>
{
    public const string NeedsATitle = "A memo needs a title.";
    public const string TooMuch = "At most a hundred litres a line.";
    public const string CannotGrow = "A memo's litres only go down.";

    private Memo() { } // EF materialization

    public string Title { get; private set; } = "";

    public decimal Litres { get; private set; }

    public static Task<Memo> Create(string title, IReadOnlyList<MemoLineSpec> lines) => Create<Memo>(() =>
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new TestRefusal(NeedsATitle, "Title");
        }

        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Quantity.Value > 100m)
            {
                throw new TestRefusal(TooMuch, $"Lines[{i}].Quantity");
            }
        }

        return new Memo { Title = title, Litres = lines.Sum(static l => l.Quantity.Value) };
    });

    /// <summary>Changes the title and the litres, which may only shrink: an operation whose request starts from what is stored.</summary>
    public void Amend(string title, decimal litres)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new TestRefusal(NeedsATitle, "Title");
        }

        if (litres > Litres)
        {
            throw new TestRefusal(CannotGrow, "Litres");
        }

        Title = title;
        Litres = litres;
    }
}
