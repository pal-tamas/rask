using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Core.Globalization;
using Rask.Testing.Fixture.LocalApp;

namespace Rask.Testing.LocalTime.Tests;

// The app these tests reference names its language in its appsettings.json alone ("Cultures": [ "hu" ]), and its
// Program.cs never runs for them: a bare OrderBy, a TestDatabase and dotnet ef all order its text in Hungarian.
public sealed class AdoptedLanguageTests
{
    private static readonly string[] Names = ["Zoltán", "Ödön", "Csaba", "Oszkár", "Cukor", "Ábel"];

    private static readonly string[] InHungarian = ["Ábel", "Cukor", "Csaba", "Oszkár", "Ödön", "Zoltán"];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void A_bare_OrderBy_in_a_test_orders_in_the_app_s_language()
    {
        var unordered = Names;

        string[] ordered = [.. unordered.OrderBy(static n => n)];

        Assert.Equal(InHungarian, ordered);
        Assert.Equal("hu", RaskCulture.App.Name);
    }

    [Fact]
    public async Task A_test_database_orders_text_in_the_app_s_language()
    {
        await using var database = await TestDatabase.Start(cancellationToken: Ct);
        foreach (var name in Names)
        {
            database.Context.Add(Shift.Starting(name, ShiftStart.Create(new DateTime(2026, 7, 8, 10, 0, 0, DateTimeKind.Utc))));
        }

        await database.Context.SaveChangesAsync(Ct);

        var ordered = await database.Context.Set<Shift>().OrderBy(s => s.Code).Select(s => s.Code).ToListAsync(Ct);

        Assert.Equal(InHungarian, ordered);
    }

    [Fact]
    public void Dotnet_ef_builds_the_app_s_context_comparing_text_in_the_language_its_appsettings_name()
    {
        var factoryType = typeof(LocalDb).Assembly.GetType("Rask.Testing.Fixture.LocalApp.__RaskLocalDbDesignTimeFactory", throwOnError: true)!;
        var factory = (IDesignTimeDbContextFactory<LocalDb>)Activator.CreateInstance(factoryType)!;

        using var context = factory.CreateDbContext(
            [$"--contentRoot={AppContext.BaseDirectory}", "--Rask:ConnectionStrings:App=Data Source=:memory:"]);

        var model = context.GetService<IDesignTimeModel>().Model;
        Assert.Equal("hu", model.FindAnnotation("Rask:TextCollation")?.Value);
    }
}
