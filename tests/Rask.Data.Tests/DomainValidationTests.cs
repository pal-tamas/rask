using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// Every save asks the domain first: what the bare columns it changes allow (a text's length, a decimal's digits, NOT
// NULL), the aggregate's own Saving() and Deleting() — and refuses with one UnprocessableContent, each failure under the
// field a form names.
public sealed class DomainValidationTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 23, 9, 0, 0, TimeSpan.Zero));

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_aggregate_is_refused_with_each_failure_under_its_field()
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan("Far too long a title", 0);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => voyage.Save(cancellationToken: Token));

        Assert.Equal(["Seats", "Title"], refused.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal([Rules.TooLong(10)], refused.Errors["Title"]);
        Assert.Equal([Voyage.SeatsOutOfRange], refused.Errors["Seats"]);
        Assert.Empty(await database.Context.Set<Voyage>().ToListAsync(Token));
    }

    [Fact]
    public async Task A_text_as_long_as_its_column_allows_is_saved()
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan("Ten chars!", 2);

        await voyage.Save(cancellationToken: Token);

        Assert.Equal("Ten chars!", (await database.Load<Voyage>(voyage.Id, Token))!.Title);
    }

    [Fact]
    public async Task A_save_asks_only_the_columns_it_changes_so_an_old_row_still_saves()
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan("North", 2);
        await voyage.Save(cancellationToken: Token);
        await database.Context.Set<Voyage>().Where(v => v.Id == voyage.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Title, "A title from before the rule"), Token);
        var stored = (await Voyage.Find(voyage.Id, Token))!;

        stored.Book(5);
        await stored.Save(cancellationToken: Token);
        stored.Rename("Still far too long");
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => stored.Save(cancellationToken: Token));

        Assert.Equal(["Title"], refused.Errors.Keys);
        Assert.Equal(5, (await database.Load<Voyage>(voyage.Id, Token))!.Seats);
    }

    [Fact]
    public async Task A_child_rows_column_is_refused_under_the_rows_path()
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan("North", 2);
        voyage.Add("Oslo", 2);
        voyage.Add("Copenhagen", 3);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => voyage.Save(cancellationToken: Token));

        Assert.Equal(["Legs[1].Port"], refused.Errors.Keys);
        Assert.Equal([Rules.TooLong(5)], refused.Errors["Legs[1].Port"]);
        Assert.Empty(await database.Context.Set<Voyage>().ToListAsync(Token));
    }

    [Theory]
    [InlineData("1234")]
    [InlineData("1234.5")]
    [InlineData("-1000")]
    public async Task A_decimal_whose_whole_part_overflows_its_columns_precision_is_refused(string fare)
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan("North", 2);
        voyage.Price(decimal.Parse(fare, System.Globalization.CultureInfo.InvariantCulture));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => voyage.Save(cancellationToken: Token));

        Assert.Equal(["Fare"], refused.Errors.Keys);
        Assert.Empty(await database.Context.Set<Voyage>().ToListAsync(Token));
    }

    [Theory]
    [InlineData("999.99")]
    [InlineData("1.50")]
    [InlineData("0.5")]
    [InlineData("-999.99")]
    public async Task A_decimal_within_its_columns_precision_and_scale_is_saved(string fare)
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan("North", 2);
        var price = decimal.Parse(fare, System.Globalization.CultureInfo.InvariantCulture);
        voyage.Price(price);

        await voyage.Save(cancellationToken: Token);

        Assert.Equal(price, (await database.Load<Voyage>(voyage.Id, Token))!.Fare);
    }

    [Theory]
    [InlineData("1.234")]
    [InlineData("999.999")]
    public async Task A_decimal_with_more_digits_after_the_point_than_its_scale_is_left_to_the_store_to_round(string fare)
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan("North", 2);
        voyage.Price(decimal.Parse(fare, System.Globalization.CultureInfo.InvariantCulture));

        await voyage.Save(cancellationToken: Token);

        Assert.NotNull(await database.Load<Voyage>(voyage.Id, Token));
    }

    [Fact]
    public async Task A_null_in_a_not_null_text_column_is_refused_as_required()
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan(null!, 2);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => voyage.Save(cancellationToken: Token));

        Assert.Equal([Rules.Required], refused.Errors["Title"]);
        Assert.Empty(await database.Context.Set<Voyage>().ToListAsync(Token));
    }

    [Fact]
    public async Task A_nullable_text_column_takes_null_and_refuses_only_what_is_too_long()
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan("North", 2);
        voyage.Remark(null);
        await voyage.Save(cancellationToken: Token);
        var stored = (await Voyage.Find(voyage.Id, Token))!;

        stored.Remark("Nine char");
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => stored.Save(cancellationToken: Token));

        Assert.Equal([Rules.TooLong(8)], refused.Errors["Note"]);
        Assert.Null((await database.Load<Voyage>(voyage.Id, Token))!.Note);
    }

    [Fact]
    public async Task A_value_object_column_is_its_value_objects_to_say_not_the_saves_column_check()
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan("North", 2);
        voyage.Mark(VoyageCode.Create("A code longer than any bare column here", nameof(Voyage.Code)));

        await voyage.Save(cancellationToken: Token);

        Assert.Equal("A code longer than any bare column here", (await database.Load<Voyage>(voyage.Id, Token))!.Code!.Value);
    }

    [Fact]
    public async Task A_refused_save_writes_nothing_and_the_fixed_aggregate_then_saves()
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan("North", 2);
        await voyage.Save(cancellationToken: Token);
        var stored = (await Voyage.Find(voyage.Id, Token))!;

        stored.Book(500);
        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => stored.Save(cancellationToken: Token));
        stored.Book(50);
        await stored.Save(cancellationToken: Token);

        var saved = await database.Load<Voyage>(voyage.Id, Token);
        Assert.Equal(50, saved!.Seats);
        Assert.Equal(2, saved.Version.Value);
    }

    [Fact]
    public async Task The_aggregates_Saving_runs_when_only_a_row_of_it_changed()
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan("North", 2);
        var leg = voyage.Add("Oslo", 2);
        voyage.Seal();
        await voyage.Save(cancellationToken: Token);
        var stored = (await Voyage.Find(voyage.Id, Token))!;

        stored.Remove(stored.Legs.Single(l => l.Id == leg.Id));
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => stored.Save(cancellationToken: Token));

        Assert.Equal("A sealed voyage needs a leg.", Assert.Single(refused.Errors["Legs"]));
    }

    [Fact]
    public async Task A_rows_failures_are_shown_under_the_row_they_are_about()
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan("North", 2);
        voyage.Add("Oslo", 2);
        voyage.Add("Copenhagen", 3).Stay(-1);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => voyage.Save(cancellationToken: Token));

        Assert.Equal(["Legs[1].Days", "Legs[1].Port"], refused.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("A leg cannot take negative days.", Assert.Single(refused.Errors["Legs[1].Days"]));
    }

    [Fact]
    public async Task Deleting_refuses_a_delete_and_the_aggregate_stays()
    {
        await using var database = await StartDatabaseAsync();
        var voyage = Voyage.Plan("North", 2);
        voyage.Add("Oslo", 2);
        voyage.Seal();
        await voyage.Save(cancellationToken: Token);

        var refused = await Assert.ThrowsAsync<InUse>(() => Voyage.Delete(voyage.Id, cancellationToken: Token));

        Assert.Equal("A sealed voyage is kept.", Assert.Single(refused.Failures).Message);
        Assert.NotNull(await database.Load<Voyage>(voyage.Id, Token));
    }

    [Fact]
    public async Task An_async_Saving_refuses_the_generated_Create_and_writes_nothing()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Charter.Create(new() { Name = "Endeavour", Guests = 2 }, Token));

        Assert.Equal(Charter.Taken, Assert.Single(refused.Errors["Name"]));
        Assert.Empty(await database.Context.Set<Charter>().ToListAsync(Token));
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), _clock);
}
