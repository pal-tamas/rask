using Rask.Testing.Fixture.Stands;

namespace Rask.Testing.Database.Tests;

/// <summary>
///     Test.FormShows tells what only the store refuses — a name already taken, a reference to no row of the tenant's —
///     as the form does when the field is left: through the dry run of an operation or a factory.
/// </summary>
public sealed class FormShowsStoreTests
{
    private static readonly Guid Acme = new("ae5f3f6b-5e0a-4b2c-9f4e-0000000000a1");
    private static readonly Guid Globex = new("ae5f3f6b-5e0a-4b2c-9f4e-0000000000b2");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_name_another_row_holds_is_shown_under_its_field_by_a_factorys_form()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        await Wharf.Build("North", Ct);

        var shows = Test.FormShows<Wharf.BuildRequest>(m => m.Name, "North", Wharf.NameTaken);

        await shows;
        Assert.True(shows.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_name_another_row_holds_is_shown_under_its_field_by_an_operations_form()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        using var acme = TenantInFlight.Use(Acme);
        await Wharf.Build("North", Ct);
        var south = (await Wharf.Build("South", Ct)).Id;

        var shows = Test.FormShows(await Wharf.RenameRequest.Of(south, Ct), m => m.Name, "North", Wharf.NameTaken);

        await shows;
        Assert.True(shows.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_reference_to_another_tenants_row_is_shown_under_its_field_by_an_operations_form()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        var theirs = WharfOperator.Named("globex");
        using (TenantInFlight.Use(Globex))
        {
            await theirs.Save(cancellationToken: Ct);
        }

        using var acme = TenantInFlight.Use(Acme);
        var north = (await Wharf.Build("North", Ct)).Id;

        var shows = Test.FormShows(await Wharf.RunByRequest.Of(north, Ct), m => m.WharfOperatorId, theirs.Id, Wharf.NoSuchOperator);

        await shows;
        Assert.True(shows.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task Another_tenants_row_in_a_list_of_references_is_shown_under_the_list_in_the_lists_words()
    {
        await using var database = await TestDatabase.Start<StandsContext>(cancellationToken: Ct);
        var (ours, theirs) = (WharfOperator.Named("acme"), WharfOperator.Named("globex"));
        using (TenantInFlight.Use(Globex))
        {
            await theirs.Save(cancellationToken: Ct);
        }

        using var acme = TenantInFlight.Use(Acme);
        await ours.Save(cancellationToken: Ct);
        var rota = await WharfRota.Create(new() { Turns = [ours.Id] }, Ct);

        var made = Test.FormShows<WharfRota.CreateRequest>(m => m.Turns, new List<Guid> { ours.Id, theirs.Id }, WharfRota.NoSuchTurn);
        var changed = Test.FormShows(await WharfRota.UpdateRequest.Of(rota.Id, Ct), m => m.Turns, new List<Guid> { theirs.Id }, WharfRota.NoSuchTurn);

        await made;
        await changed;
        Assert.Equal([ours.Id], (await WharfRota.UpdateRequest.Of(rota.Id, Ct)).Turns);
    }
}
