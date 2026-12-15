using System.Security.Claims;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Rask.Core.Forms;
using Rask.Wire;

namespace Rask.Data.Tests;

// An entry's request — `Galleon.CreateRequest`, `Galleon.UpdateRequest`, `Convoy.LineRequest` — handed to the overload that
// takes it: a number left unset refused as required under its name, a stored aggregate read into one, and a row's refusal
// under its place.
public sealed class RequestEntryTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_create_request_is_saved_through_the_entry_that_takes_it()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());

        var galleon = await Galleon.Create(new Galleon.CreateRequest { Name = "Revenge", Guns = 12 }, Token);

        var stored = await database.Load<Galleon>(galleon.Id, Token);
        Assert.Equal(("Revenge", 12), (stored!.Name, stored.Guns));
    }

    [Fact]
    public async Task A_number_left_unset_is_refused_as_required_under_its_name()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Galleon.Create(new Galleon.CreateRequest { Name = "Revenge" }, Token));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(["Guns"], failure.Fields);
        Assert.Equal(Rules.Required, failure.Message);
    }

    [Fact]
    public async Task A_validator_written_for_the_request_refuses_it_under_its_member_when_the_entry_is_called_with_it()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        RaskValidators.Register(typeof(Galleon.CreateRequest), static _ => new NoKraken());

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Galleon.Create(new Galleon.CreateRequest { Name = "Kraken", Guns = 2 }, Token));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(["Name"], failure.Fields);
        Assert.Equal(NoKraken.Said, failure.Message);
    }

    [Fact]
    public void A_number_is_unset_until_it_is_set_and_a_bound_control_reads_it_empty_meanwhile()
    {
        var request = new Galleon.ArmRequest();
        var bound = ExpressionAccessor.Parse(() => request.Guns);

        var before = (((IUnsetMembers)request).IsUnset("Guns"), bound.Getter());
        request.Guns = 0;
        var after = (((IUnsetMembers)request).IsUnset("Guns"), bound.Getter());

        Assert.Equal((true, (object?)null), before);
        Assert.Equal((false, (object?)0), after);
    }

    [Fact]
    public async Task An_update_request_is_read_off_the_stored_aggregate_at_its_version_and_a_save_since_is_refused()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Quartermaster());
        var galleon = await Galleon.Create("Revenge", 12, Token);

        var request = await Galleon.UpdateRequest.Of(galleon.Id, Token);
        var read = (request.Name, request.Version);
        request.Name = "Ranger";
        await Galleon.Update(galleon.Id, request, Token);
        var stale = await Assert.ThrowsAsync<Stale>(() => Galleon.Update(galleon.Id, request, Token));

        Assert.Equal(("Revenge", (RowVersion?)new RowVersion(1)), read);
        Assert.Equal("Ranger", (await database.Load<Galleon>(galleon.Id, Token))!.Name);
        Assert.NotNull(stale);
    }

    [Fact]
    public async Task A_request_of_an_id_nothing_is_stored_under_is_not_found()
    {
        await using var database = await StartDatabaseAsync();

        var missing = await Assert.ThrowsAnyAsync<NotFound>(() => Galleon.UpdateRequest.Of(Guid.CreateVersion7(), Token));

        Assert.NotNull(missing);
    }

    [Fact]
    public async Task A_rows_refusal_is_told_under_its_place_and_a_row_left_empty_as_required()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = Convoy.Assembled("North", new ConvoyTruckSpec(null, "AAA-111", ConvoyLoad.Create(10)));
        await convoy.Save(cancellationToken: Token);

        var request = await Convoy.LineRequest.Of(convoy.Id, Token);
        request.Trucks.Add(new() { Plate = Convoy.Banned, Load = 3 });
        var banned = await Assert.ThrowsAnyAsync<Conflict>(() => Convoy.Line(convoy.Id, request, Token));
        request.Trucks[1] = new() { Plate = "CCC-333" };
        var empty = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Convoy.Line(convoy.Id, request, Token));

        Assert.Equal(["Trucks[1].Plate"], banned.Failures.SelectMany(static f => f.Fields));
        Assert.Equal(["Trucks[1].Load"], empty.Failures.SelectMany(static f => f.Fields));
    }

    private static ClaimsPrincipal Quartermaster() =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, "Quartermaster")], "Test"));

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    // An app's own rule for the request, asynchronous as a lookup would be: no galleon is named Kraken.
    private sealed class NoKraken : AbstractValidator<Galleon.CreateRequest>
    {
        public const string Said = "No galleon is named Kraken.";

        public NoKraken() =>
            RuleFor(static r => r.Name).MustAsync(static async (name, cancellationToken) =>
            {
                await Task.Yield();
                return !string.Equals(name, "Kraken", StringComparison.Ordinal);
            }).WithMessage(Said);
    }
}
