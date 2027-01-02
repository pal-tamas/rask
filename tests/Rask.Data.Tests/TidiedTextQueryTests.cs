using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>A package card's number as a card file writes it, its quotes and equals signs dropped, kept in capitals.</summary>
public sealed partial record TidyCardNumber(string Value) : Text(Value, MaxLength: 50, Upper: true)
{
    protected override string Normalize(string text) => text.Replace("=", "").Replace("\"", "").Replace("'", "");
}

/// <summary>A package card, found by its number.</summary>
public sealed class TidyPackageCard : Aggregate<int>
{
    private TidyPackageCard() { }

    public TidyCardNumber Number { get; private set; }

    public static TidyPackageCard Issue(string number) => new() { Number = TidyCardNumber.Create(number, nameof(Number)) };
}

/// <summary>
/// A text value object that tidies itself is stored as it keeps the text, so a lookup made from the raw text of a file
/// finds the row: the parameter is tidied the same way before the query compares it.
/// </summary>
public sealed class TidiedTextQueryTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_lookup_by_the_raw_text_finds_the_row_stored_as_it_was_tidied()
    {
        var token = TestContext.Current.CancellationToken;
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: token);
        await TidyPackageCard.Issue("=\"ab12\"").Save(cancellationToken: token);
        var raw = " ='AB12' ";

        var number = TidyCardNumber.Create(raw);
        var found = await database.Context.Set<TidyPackageCard>().CountAsync(c => c.Number == number, token);
        var stored = await database.Context.Set<TidyPackageCard>().Select(c => c.Number.Value).SingleAsync(token);

        Assert.Equal(1, found);
        Assert.Equal("AB12", stored);
    }
}
