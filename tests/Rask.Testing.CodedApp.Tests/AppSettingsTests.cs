using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Rask.Values;

namespace Rask.Testing.CodedApp.Tests;

// The app these tests reference names its language, its zone and how it keeps moments in its Program.cs alone —
// AddRask(culture: Culture.Hu, timeZone: "Europe/Budapest", storedTimes: StoredTimes.Local) — and nothing here repeats them:
// no module initializer, no appsettings.json. The tests run as the app does all the same.
public sealed class AppSettingsTests
{
    private static readonly string[] Names = ["Zoltán", "Ödön", "Csaba", "Oszkár", "Cukor", "Ábel"];

    private static readonly string[] InHungarian = ["Ábel", "Cukor", "Csaba", "Oszkár", "Ödön", "Zoltán"];

    private static readonly DateTime SummerNoon = new(2026, 7, 8, 10, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Made by the runner as it finds and starts the tests: before any test begins, and before Rask's per-test hook runs.
    public static TheoryData<string, string> SeenBeforeATestBegins => new() { { Clock.Zone.Id, CultureInfo.CurrentUICulture.Name } };

    [Theory]
    [MemberData(nameof(SeenBeforeATestBegins))]
    public void What_runs_before_a_test_begins_already_runs_on_the_app_s_clock_and_language(string zone, string language)
    {
        var app = (Zone: "Europe/Budapest", Language: "hu");

        var seen = (Zone: zone, Language: language);

        Assert.Equal(app, seen);
    }

    [Fact]
    public void A_test_shows_the_wall_clock_the_app_s_host_shows()
    {
        var before = Clock.Zone.Id;

        var page = Rendered.Visit("/");

        Assert.Equal("Europe/Budapest", before);
        Assert.Equal(before, page.TextOf("#zone"));
    }

    [Fact]
    public async Task A_test_database_keeps_a_moment_as_the_wall_clock_the_app_s_code_names()
    {
        await using var database = await TestDatabase.Start(cancellationToken: Ct);
        database.Context.Add(Shift.Starting("noon", ShiftStart.Create(SummerNoon)));
        await database.Context.SaveChangesAsync(Ct);

        var stored = await Stored(database.Context, "noon");

        Assert.Equal("2026-07-08 12:00:00", stored);
    }

    [Fact]
    public void A_bare_OrderBy_in_a_test_orders_in_the_language_the_app_s_code_names()
    {
        var unordered = Names;

        string[] ordered = [.. unordered.OrderBy(static n => n)];

        Assert.Equal(InHungarian, ordered);
    }

    // What the column holds, as SQLite keeps it: the table's and the columns' names as the model gives them.
    private static async Task<string> Stored(DbContext context, string code)
    {
        var entity = context.Model.FindEntityType(typeof(Shift))!;
        var column = entity.FindProperty(nameof(Shift.Start))!.GetColumnName();
        var codes = entity.FindProperty(nameof(Shift.Code))!.GetColumnName();
#pragma warning disable EF1002 // the names are the model's, the code the test's own constant
        return await context.Database
            .SqlQueryRaw<string>($"SELECT \"{column}\" AS \"Value\" FROM \"{entity.GetTableName()}\" WHERE \"{codes}\" = '{code}'")
#pragma warning restore EF1002
            .SingleAsync(Ct);
    }
}
