using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Globalization;
using Rask.Testing.Fixture.Pumps;
using Rask.Values;

namespace Rask.Testing.Database.Tests;

// The sentences Rask.Data makes of the model's names — a value taken, a row that is not there — follow the app's culture in
// a test that starts no host (TA, 2026-12-19: a Hungarian app's tests, registering AddRaskCulture with "hu", read "A … with
// this … already exists." — the Hungarian came only from a running host). Hungarian when the app's culture is hu, the
// default text otherwise. A host says them the same way (FormStoreFailureTests, FormUniqueValueTests in Rask.Server.Tests).
public sealed class ModelSentenceCultureTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_taken_value_is_refused_in_hungarian_when_the_apps_culture_is_hu()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(services: Speaking(Culture.Hu), cancellationToken: Ct);

        var refused = await TakenTwiceAsync();

        Assert.Equal("Ilyen móló, szám már létezik: bak.", refused);
    }

    [Fact]
    public async Task A_taken_value_is_refused_in_the_default_language_when_the_apps_culture_is_not_hu()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(services: Speaking(Culture.En), cancellationToken: Ct);

        var refused = await TakenTwiceAsync();

        Assert.Equal("A bak with this móló, szám already exists.", refused);
    }

    [Fact]
    public async Task A_taken_value_is_refused_in_the_default_language_when_the_app_names_no_culture()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(cancellationToken: Ct);

        var refused = await TakenTwiceAsync();

        Assert.Equal("A bak with this móló, szám already exists.", refused);
    }

    [Fact]
    public async Task A_row_that_is_not_there_is_said_in_hungarian_when_the_apps_culture_is_hu()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(services: Speaking(Culture.Hu), cancellationToken: Ct);

        var missing = await Assert.ThrowsAnyAsync<NotFound>(() => Company.Find(Guid.Empty, cancellationToken: Ct));

        Assert.Equal("Nincs ilyen company.", missing.Sentence);
    }

    [Fact]
    public async Task A_row_that_is_not_there_is_said_in_the_default_language_when_the_apps_culture_is_not_hu()
    {
        await using var database = await TestDatabase.Start<PumpsContext>(services: Speaking(Culture.En), cancellationToken: Ct);

        var missing = await Assert.ThrowsAnyAsync<NotFound>(() => Company.Find(Guid.Empty, cancellationToken: Ct));

        Assert.Equal("No such company.", missing.Sentence);
    }

    // The class's own name, in the reader's words, and its key for the log alone.
    [Theory]
    [InlineData("hu", "Nincs ilyen bak.", "Nincs ilyen bak: 00000000-0000-0000-0000-000000000000.")]
    [InlineData("en", "No such bak.", "No such bak: 00000000-0000-0000-0000-000000000000.")]
    public async Task A_row_that_is_not_there_is_called_what_its_class_is_displayed_as(string language, string sentence, string logged)
    {
        await using var database = await TestDatabase.Start<PumpsContext>(services: Speaking(Culture.Of(language)), cancellationToken: Ct);

        var missing = await Assert.ThrowsAnyAsync<NotFound>(() => Bollard.Find(Guid.Empty, cancellationToken: Ct));

        Assert.Equal((sentence, logged), (missing.Sentence, missing.Message));
    }

    private static async Task<string> TakenTwiceAsync()
    {
        await Bollard.On("North", 3).Save(cancellationToken: Ct);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Bollard.On("North", 3).Save(cancellationToken: Ct));
        return Assert.Single(refused.Failures).Message;
    }

    // The culture options the app's host registers, with no host started.
    private static Action<IServiceCollection> Speaking(Culture language) =>
        services => services.AddRaskCulture(c => c.SupportedCultures.Add(language));
}
