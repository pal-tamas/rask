using Microsoft.EntityFrameworkCore;

namespace Rask.Testing.LocalTime.Tests;

// The app these tests reference keeps its moments as the wall clock of Budapest ("Cultures": [ "hu" ], whose home region
// keeps that one zone, and "StoredTimes": "Local" in its appsettings.json — no "TimeZone"), and its Program.cs never runs
// for them: a TestDatabase keeps a moment as the app's database does all the same.
public sealed class AdoptedStoredTimesTests
{
    private static readonly DateTime SummerNoon = new(2026, 7, 8, 10, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_test_database_keeps_a_moment_as_the_wall_clock_of_the_app_s_zone()
    {
        await using var database = await TestDatabase.Start(cancellationToken: Ct);
        database.Context.Add(Shift.Starting("noon", ShiftStart.Create(SummerNoon)));
        await database.Context.SaveChangesAsync(Ct);

        var stored = await Stored(database.Context, "noon");
        var read = await database.Context.Set<Shift>().Where(s => s.Code == "noon").Select(s => s.Start).SingleAsync(Ct);

        Assert.Equal("2026-07-08 12:00:00", stored);
        Assert.Equal(new DateTimeOffset(SummerNoon), read!.Utc);
    }

    [Fact]
    public void The_tests_adopt_the_zone_of_the_app_s_home_region_with_no_zone_named()
    {
        var language = Rask.Core.Globalization.RaskCulture.App.Name;

        var region = Rask.Core.Globalization.RaskCulture.HomeRegion;

        Assert.Equal("hu", language);
        Assert.Equal(Country.HU, region);
        Assert.Equal("Europe/Budapest", Clock.Zone.Id);
    }

    [Fact]
    public void The_tests_show_the_wall_clock_the_app_s_host_shows()
    {
        var before = Clock.Zone.Id;

        var page = Rendered.Visit("/");

        Assert.Equal("Europe/Budapest", before);
        Assert.Equal(before, page.TextOf("#zone"));
    }

    [Fact]
    public async Task A_test_keeps_moments_as_the_UTC_instant_inside_its_own_scope()
    {
        using var utc = Test.StoredTimes(StoredTimes.Utc);
        await using var database = await TestDatabase.Start<UtcShifts>(cancellationToken: Ct);
        database.Context.Add(Shift.Starting("noon", ShiftStart.Create(SummerNoon)));
        await database.Context.SaveChangesAsync(Ct);

        var stored = await Stored(database.Context, "noon");

        Assert.Equal("2026-07-08 10:00:00", stored);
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
