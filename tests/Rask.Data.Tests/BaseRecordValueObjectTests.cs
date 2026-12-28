using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data.Tests;

/// <summary>
/// A value object declared from a base record, stored: one column for one value and complex columns for several,
/// the length and precision it declares, a stored value loaded as it is, and the rules a generated model asks.
/// </summary>
public sealed class BaseRecordValueObjectTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Each_one_value_object_round_trips_as_one_column()
    {
        await using var database = await StartDatabaseAsync();
        var inspected = new DateOnly(2024, 5, 1);
        var fueled = new DateTime(2024, 5, 1, 14, 35, 12);
        var lorry = Rig.Of("  Ada  ", "ABC-123", 120.5m, 3, chip: " C1 ", inspected: inspected, fueled: fueled);
        await lorry.Save(cancellationToken: TestContext.Current.CancellationToken);

        var stored = await database.Load<Rig>(lorry.Id, TestContext.Current.CancellationToken);

        Assert.Equal("Ada", stored!.Driver.Value);
        Assert.Equal(" C1 ", stored.Chip!.Value);
        Assert.Equal("ABC-123", stored.Plate.Value);
        Assert.Equal(120.5m, stored.Tank.Value);
        Assert.Equal(3, stored.Axles.Value);
        Assert.Equal(inspected, stored.Inspected!.Value);
        Assert.Equal(RigFueled.Create(fueled), stored.Fueled);
        var type = database.Context.Model.FindEntityType(typeof(Rig))!;
        Assert.Equal(typeof(string), type.FindProperty(nameof(Rig.Driver))!.GetValueConverter()!.ProviderClrType);
        Assert.DoesNotContain(type.GetComplexProperties(), p => p.Name == nameof(Rig.Driver));
    }

    [Fact]
    public async Task A_value_object_of_several_members_round_trips_as_complex_columns()
    {
        await using var database = await StartDatabaseAsync();
        var haul = Haul.Of("Ada", 10, 20);
        haul.Reopen(new DateOnly(2026, 3, 1), 7.5m);
        await haul.Save(cancellationToken: TestContext.Current.CancellationToken);

        var stored = await database.Load<Haul>(haul.Id, TestContext.Current.CancellationToken);

        Assert.Equal(RigKm.Create(10, 20), stored!.Km);
        Assert.Equal(RigOpening.Create(new DateOnly(2026, 3, 1), 7.5m), stored.Opening);
        Assert.Contains(database.Context.Model.FindEntityType(typeof(Haul))!.GetComplexProperties(), p => p.Name == nameof(Haul.Km));
    }

    [Fact]
    public async Task The_column_takes_the_length_and_precision_the_value_object_declares()
    {
        await using var database = await StartDatabaseAsync();

        var type = database.Context.Model.FindEntityType(typeof(Rig))!;

        Assert.Equal(20, type.FindProperty(nameof(Rig.Driver))!.GetMaxLength());
        Assert.Equal(RigLimits.Chip, type.FindProperty(nameof(Rig.Chip))!.GetMaxLength());
        Assert.Null(type.FindProperty(nameof(Rig.Plate))!.GetMaxLength());
        Assert.Equal(9, type.FindProperty(nameof(Rig.Tank))!.GetPrecision());
        Assert.Equal(2, type.FindProperty(nameof(Rig.Tank))!.GetScale());
        Assert.Equal(new ValueFacets(MaxLength: 12), RigChip.__Facets);
    }

    [Fact]
    public async Task A_stored_value_its_rules_now_refuse_is_loaded_as_it_was_stored()
    {
        await using var database = await StartDatabaseAsync();
        var token = TestContext.Current.CancellationToken;
        var lorry = Rig.Of("Ada", "ABC-123", 10, 3);
        await lorry.Save(cancellationToken: token);
        var haul = Haul.Of("Bea", 10, 20);
        await haul.Save(cancellationToken: token);
        var tooLong = new string('x', 30);
        await WritePastTheRulesAsync(database, typeof(Rig), "\"Driver\" = {0}, \"Plate\" = {1}", tooLong, "nonsense");
        await WritePastTheRulesAsync(database, typeof(Haul), "\"Driver\" = {0}, \"Km_End\" = {1}", " padded ", 5);

        var rig = await database.Load<Rig>(lorry.Id, token);
        var loaded = await database.Load<Haul>(haul.Id, token);
        var queried = await Rig.Where(r => r.Id == lorry.Id).First(token);

        Assert.Equal(tooLong, rig!.Driver.Value);
        Assert.Equal("nonsense", rig.Plate.Value);
        Assert.Equal((10, 5), (loaded!.Km.Start, loaded.Km.End));
        Assert.Equal(" padded ", loaded.Driver.Value);
        Assert.Equal(tooLong, queried.Driver.ToString());
        Assert.False(RowLoading.IsOn);
    }

    [Fact]
    public async Task A_tracked_edit_saves_while_another_stored_value_breaks_its_rules()
    {
        await using var database = await StartDatabaseAsync();
        var token = TestContext.Current.CancellationToken;
        var haul = Haul.Of("Ada", 10, 20);
        await haul.Save(cancellationToken: token);
        await WritePastTheRulesAsync(database, typeof(Haul), "\"Driver\" = {0}, \"Km_End\" = {1}", new string('x', 30), 5);
        await using var context = Db.CreateOwnContext();
        var tracked = await context.Set<Haul>().SingleAsync(h => h.Id == haul.Id, token);

        tracked.Reopen(new DateOnly(2026, 3, 1), 2m);
        await context.SaveChangesAsync(token);

        var stored = await database.Load<Haul>(haul.Id, token);
        Assert.Equal(2m, stored!.Opening.Quantity);
        Assert.Equal(5, stored.Km.End);
        Assert.Equal(30, stored.Driver.Value.Length);
    }

    [Fact]
    public async Task A_failed_materialization_leaves_the_next_Create_checking_its_rules()
    {
        await using var database = await StartDatabaseAsync();
        var token = TestContext.Current.CancellationToken;
        var row = Sealed.Of(1);
        await row.Save(cancellationToken: token);
        await WritePastTheRulesAsync(database, typeof(Sealed), "\"Seal_Count\" = {0}", -1);
        var raw = Record.Exception(() => database.Context.Set<Sealed>().AsNoTracking().ToList());
        var afterTheRawQuery = RowLoading.IsOn;

        var read = await Record.ExceptionAsync(() => database.Load<Sealed>(row.Id, token));

        Assert.IsType<InvalidOperationException>(raw);
        Assert.IsType<InvalidOperationException>(read);
        Assert.False(afterTheRawQuery);
        Assert.False(RowLoading.IsOn);
        Assert.ThrowsAny<UnprocessableContent>(() => RigKm.Create(5, 1));
    }

    [Fact]
    public void Check_answers_a_hand_written_form_what_Create_would_refuse_with()
    {
        Rask.Core.Forms.Validate<string> driver = RigDriver.Check;
        Rask.Core.Forms.Validate<long> axles = RigAxles.Check;

        var empty = driver("");
        var tooLong = driver(new string('x', 21));
        var tooFew = axles(1);

        Assert.Equal(["This field is required."], empty);
        Assert.Equal(["Enter at most 20 characters."], tooLong);
        Assert.Equal(["Enter 2 or more."], tooFew);
        Assert.Empty(driver("Ada"));
    }

    [Fact]
    public async Task A_one_member_Value_record_and_an_int_Whole_are_one_column_each_and_a_refusal_names_the_field()
    {
        await using var database = await StartDatabaseAsync();
        var token = TestContext.Current.CancellationToken;
        var entity = database.Context.Model.FindEntityType(typeof(Ladder))!;

        var created = await Ladder.Create(new() { Rank = 2, Seats = 4 }, token);
        var made = Assert.ThrowsAny<UnprocessableContent>(() => RigRank.Create(0, "Rank"));

        Assert.Equal(typeof(int), entity.FindProperty(nameof(Ladder.Rank))!.GetValueConverter()!.ProviderClrType);
        Assert.Equal(typeof(int), entity.FindProperty(nameof(Ladder.Seats))!.GetValueConverter()!.ProviderClrType);
        Assert.Equal((2, 4), (created.Rank.Value, created.Seats.Value));
        Assert.Equal([("Rank", RigRank.AtLeastOne)], made.Failures.Select(f => (f.Fields.Single(), f.Message)));
    }

    [Fact]
    public void A_text_that_is_not_required_keeps_an_empty_value_and_still_checks_a_filled_one()
    {
        var blank = RigNote.Create("   ");
        var tooLong = RigNote.TryCreate("123456", out _, out var problems);
        var optional = RigNote.CreateOptional("");

        Assert.Equal("", blank.Value);
        Assert.False(tooLong);
        Assert.Equal(["Enter at most 5 characters."], problems.Select(p => p.Message));
        Assert.Null(optional);
    }

    [Fact]
    public async Task A_text_that_is_not_required_is_created_empty_and_saved_empty()
    {
        await using var database = await StartDatabaseAsync();

        var created = await Notebook.Create(new() { Note = "   " }, TestContext.Current.CancellationToken);

        Assert.Equal("", (await database.Load<Notebook>(created.Id, TestContext.Current.CancellationToken))!.Note.Value);
    }

    [Fact]
    public void Every_base_prints_its_value_culture_invariant_whatever_the_culture()
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("hu-HU");
        try
        {
            var litres = RigLitres.Create(1234.5m).ToString();
            var axles = RigAxles.Create(9).ToString();
            var day = RigInspected.Create(new DateOnly(2026, 1, 31)).ToString();

            Assert.Equal("1234.5", litres);
            Assert.Equal("9", axles);
            Assert.Equal("2026-01-31", day);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public async Task A_moment_is_stored_as_one_date_and_time_column()
    {
        await using var database = await StartDatabaseAsync();

        var fueled = database.Context.Model.FindEntityType(typeof(Rig))!.FindProperty(nameof(Rig.Fueled))!;

        Assert.Equal(typeof(DateTime), fueled.GetValueConverter()!.ProviderClrType);
        Assert.Equal("TEXT", fueled.GetColumnType());
    }

    [Fact]
    public async Task An_optional_complex_value_left_empty_reads_back_as_none_on_both_faces()
    {
        await using var database = await StartDatabaseAsync();
        var empty = Tankyard.Of("Empty");
        var opened = Tankyard.Of("Opened");
        opened.Open(new DateTime(2026, 3, 1), 1234.5678901234567891m);
        await empty.Save(cancellationToken: TestContext.Current.CancellationToken);
        await opened.Save(cancellationToken: TestContext.Current.CancellationToken);

        var storedEmpty = await database.Load<Tankyard>(empty.Id, TestContext.Current.CancellationToken);
        var storedOpened = await database.Load<Tankyard>(opened.Id, TestContext.Current.CancellationToken);
        var rows = await Tankyard.OrderBy(d => d.Name);
        var withStart = await Tankyard.Count(d => d.Start!.Quantity.Value > 1000m, TestContext.Current.CancellationToken);

        Assert.Null(storedEmpty!.Start);
        Assert.Equal(RigStart.Create(new DateTime(2026, 3, 1), RigQuantity.Create(1234.5678901234567891m)), storedOpened!.Start);
        Assert.Equal(["Empty", "Opened"], rows.Select(r => r.Name));
        Assert.Null(rows[0].Start);
        Assert.Equal(RigStart.Create(new DateTime(2026, 3, 1), RigQuantity.Create(1234.5678901234567891m)), rows[1].Start);
        Assert.Equal(1, withStart);
    }

    [Fact]
    public async Task The_generated_writes_store_an_optional_complex_value_and_take_it_away_again()
    {
        await using var database = await StartDatabaseAsync();
        var token = TestContext.Current.CancellationToken;

        var created = Tankyard.Of("Yard");
        await created.Save(cancellationToken: token);

        await Tankyard.Update(created.Id, new() { Name = "Yard", Start = new() { Date = new DateTime(2026, 3, 1), Quantity = 50m } }, token);
        var opened = await database.Load<Tankyard>(created.Id, token);
        await Tankyard.Update(created.Id, new() { Name = "Yard", Start = null }, token);
        var closed = await database.Load<Tankyard>(created.Id, token);
        var row = await Tankyard.Where(t => t.Id == created.Id).First(token);

        Assert.Null(created.Start);
        Assert.Equal(RigStart.Create(new DateTime(2026, 3, 1), RigQuantity.Create(50m)), opened!.Start);
        Assert.Null(closed!.Start);
        Assert.Null(row.Start);
    }

    [Fact]
    public async Task A_value_object_held_inside_a_complex_value_shapes_its_column_as_it_does_on_its_own()
    {
        await using var database = await StartDatabaseAsync();

        var start = database.Context.Model.FindEntityType(typeof(Tankyard))!.FindComplexProperty(nameof(Tankyard.Start))!.ComplexType;
        var quantity = start.FindProperty(nameof(RigStart.Quantity))!;

        Assert.Equal((32, 16), (quantity.GetPrecision(), quantity.GetScale()));
    }

    // Written past the rules on purpose: a row stored before a rule was tightened. The table name comes from the
    // model, the values are parameters.
    private static async Task WritePastTheRulesAsync(TestDatabase database, Type entity, string set, params object[] values)
    {
        var table = database.Context.Model.FindEntityType(entity)!.GetTableName();
#pragma warning disable EF1002
        await database.Context.Database.ExecuteSqlRawAsync(
            $"UPDATE \"{table}\" SET {set}", values, TestContext.Current.CancellationToken);
#pragma warning restore EF1002
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
