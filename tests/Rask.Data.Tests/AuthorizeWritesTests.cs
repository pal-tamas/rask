using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data.Tests;

// Who may write an aggregate is its [Authorize]: every write asks it — the generated entries, and the writes that are no
// entry (Save(), X.Create(x), X.Update(id, x => …), X.Delete(id), x.Delete() then Save()) — the method's own over the
// aggregate's, refusing with a Forbidden; its roles before anything is read, its policy of the aggregate itself. A step's
// or a factory's own guards its entry: a save, and an insert the app's own code makes, ask the aggregate's.
// Current.IsAuthorized answers by the same rule.
public sealed class AuthorizeWritesTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Authorize_on_the_aggregate_is_asked_by_every_generated_entry()
    {
        await using var database = await StartDatabaseAsync();
        var lantern = await KeptAsync();

        using var signedIn = Current.UsePrincipal(Signed("Sailor"));

        await Assert.ThrowsAnyAsync<Forbidden>(() => Lantern.Create(new() { Name = "Pier", Hours = 1 }, Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => Lantern.Update(lantern.Id, new RowVersion(1), new() { Name = "Pier", Hours = 1 }, Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => Lantern.Polish(lantern.Id, new RowVersion(1), Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => Lantern.Delete(lantern.Id, new RowVersion(1), Token));
        Assert.Equal(("Harbour", 0), await StoredAsync(database, lantern.Id));
    }

    // What a gate shows is one thing, what a write admits another: a button that a gate should have kept from the reader does nothing.
    [Fact]
    public async Task A_button_the_reader_should_never_have_seen_writes_nothing()
    {
        await using var database = await StartDatabaseAsync();
        var lantern = await KeptAsync();
        foreach (var (role, stored) in new[] { ("Sailor", ("Harbour", 0)), ("Keeper", ("HARBOUR", 0)) })
        {
            using var signedIn = Current.UsePrincipal(Signed(role));
            var page = Testing.Rendered.Render(() => Markup.Div[
                Markup.Button.Class("delete").OnClick(async () => { if (role == "Sailor") { await Lantern.Delete(lantern.Id); } })["Delete"],
                Markup.Button.Class("polish").OnClick(async () => await Lantern.Polish(lantern.Id))["Polish"]
            ]);

            _ = await Record.ExceptionAsync(() => page.On(".delete").Click());
            _ = await Record.ExceptionAsync(() => page.On(".polish").Click());

            // The keeper's press on the same button is what shows that it writes when it may.
            Assert.Equal(stored, await StoredAsync(database, lantern.Id));
        }
    }

    [Fact]
    public async Task The_writes_that_are_no_entry_ask_it_too_before_anything_is_read()
    {
        await using var database = await StartDatabaseAsync();
        var lantern = await KeptAsync();
        var pier = await GeneratedDrafts.Unsaved(() => Lantern.Create(new() { Name = "Pier", Hours = 1 }));
        var applied = false;

        using var signedIn = Current.UsePrincipal(Signed("Sailor"));
        var found = (await Lantern.Find(lantern.Id, Token))!;
        found.Polish();

        await Assert.ThrowsAnyAsync<Forbidden>(() => Lantern.Update(lantern.Id, _ => { applied = true; }, cancellationToken: Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => Lantern.Delete(lantern.Id, db: database.Context, cancellationToken: Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => found.Save(cancellationToken: Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => pier.Save(cancellationToken: Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => Lantern.Create(pier, cancellationToken: Token));
        found.Delete();
        await Assert.ThrowsAnyAsync<Forbidden>(() => found.Save(cancellationToken: Token));
        Assert.False(applied);
        Assert.Equal(("Harbour", 0), await StoredAsync(database, lantern.Id));
    }

    [Fact]
    public async Task A_holder_of_the_role_writes_through_every_one_of_them()
    {
        await using var database = await StartDatabaseAsync();
        var lantern = await KeptAsync();

        using var signedIn = Current.UsePrincipal(Signed("Keeper"));
        await Lantern.Polish(lantern.Id, new RowVersion(1), Token);
        await Lantern.Update(lantern.Id, l => l.Light(3), version: new RowVersion(2), cancellationToken: Token);
        var pier = await GeneratedDrafts.Unsaved(() => Lantern.Create(new() { Name = "Pier", Hours = 1 }));
        await pier.Save(cancellationToken: Token);
        await Lantern.Delete(pier.Id, cancellationToken: Token);

        Assert.Equal(("HARBOUR", 3), await StoredAsync(database, lantern.Id));
        Assert.Null(await database.Load<Lantern>(pier.Id, Token));
    }

    [Fact]
    public async Task A_steps_own_Authorize_wins_over_the_aggregates_through_its_entry_but_not_through_a_save()
    {
        await using var database = await StartDatabaseAsync();
        var lantern = await KeptAsync();

        using var signedIn = Current.UsePrincipal(Signed("Lamplighter"));
        await Lantern.Light(lantern.Id, new RowVersion(1), 6, Token);
        var found = (await Lantern.Find(lantern.Id, Token))!;
        found.Light(9);

        await Assert.ThrowsAnyAsync<Forbidden>(() => found.Save(cancellationToken: Token));
        Assert.Equal(("Harbour", 6), await StoredAsync(database, lantern.Id));
    }

    [Fact]
    public async Task AllowAnonymous_on_a_step_opens_it_to_anyone_even_nobody_signed_in()
    {
        await using var database = await StartDatabaseAsync();
        var lantern = await KeptAsync();

        await Lantern.Report(lantern.Id, new RowVersion(1), Token);

        Assert.Equal(("Harbour", 1), await StoredAsync(database, lantern.Id));
    }

    [Fact]
    public async Task Work_with_no_principal_such_as_a_job_is_refused_every_guarded_write()
    {
        await using var database = await StartDatabaseAsync();
        var lantern = await KeptAsync();

        var refused = await Assert.ThrowsAsync<NotAdmitted>(() => Lantern.Polish(lantern.Id, new RowVersion(1), Token));

        Assert.False(refused.IsAuthenticated);
        Assert.Contains("Lantern.Polish needs one of the roles 'Keeper'", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_authorize_on_an_interface_closes_every_write_of_an_aggregate_that_carries_it()
    {
        await using var database = await StartDatabaseAsync();
        var green = await GeneratedDrafts.Unsaved(() => Buoy.Create(new() { Name = "Green" }));

        using (Current.UsePrincipal(Signed("Sailor")))
        {
            await Assert.ThrowsAnyAsync<Forbidden>(() => Buoy.Create(new() { Name = "Red" }, Token));
            await Assert.ThrowsAnyAsync<Forbidden>(() => green.Save(cancellationToken: Token));
        }

        using var signedIn = Current.UsePrincipal(Signed("Harbourmaster"));
        var buoy = await Buoy.Create(new() { Name = "Red" }, Token);

        Assert.NotNull(await database.Load<Buoy>(buoy.Id, Token));
    }

    [Fact]
    public async Task The_rules_of_Create_Update_and_Delete_are_asked_by_the_writes_of_those_names_that_are_no_entry()
    {
        await using var database = await StartDatabaseAsync();
        Galleon galleon;
        using (Current.UsePrincipal(Signed("Quartermaster")))
        {
            galleon = await Galleon.Create("Revenge", 12, Token);
        }

        var expedition = Expedition.Planned("North", 2);
        await expedition.Save(cancellationToken: Token);

        await Assert.ThrowsAnyAsync<Forbidden>(() => Galleon.Update(galleon.Id, g => g.Arm(40), cancellationToken: Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => Expedition.Delete(expedition.Id, db: database.Context, cancellationToken: Token));
        expedition.Delete();
        await Assert.ThrowsAnyAsync<Forbidden>(() => expedition.Save(cancellationToken: Token));
        Assert.Equal(12, (await database.Load<Galleon>(galleon.Id, Token))!.Guns);
        Assert.NotNull(await database.Load<Expedition>(expedition.Id, Token));
    }

    [Fact]
    public async Task A_resource_policy_lets_the_logs_own_keeper_write_it()
    {
        await using var database = await StartDatabaseAsync();
        using var services = Policies();
        using var ambient = Ambient.Enter(services);
        using var signedIn = Current.UsePrincipal(Named("ann"));

        var log = await CaptainsLog.Create("ann", Token);
        await CaptainsLog.Note(log.Id, new RowVersion(1), Token);

        Assert.Equal(1, (await database.Load<CaptainsLog>(log.Id, Token))!.Lines);
    }

    [Fact]
    public async Task A_resource_policy_refuses_anyone_else_the_aggregate_as_it_is_loaded_or_built()
    {
        await using var database = await StartDatabaseAsync();
        using var services = Policies();
        using var ambient = Ambient.Enter(services);
        CaptainsLog log;
        using (Current.UsePrincipal(Named("ann")))
        {
            log = await CaptainsLog.Create("ann", Token);
        }

        using var signedIn = Current.UsePrincipal(Named("bob"));

        await Assert.ThrowsAnyAsync<Forbidden>(() => CaptainsLog.Note(log.Id, new RowVersion(1), Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => CaptainsLog.Create("ann", Token));
        Assert.Equal(0, (await database.Load<CaptainsLog>(log.Id, Token))!.Lines);
    }

    [Fact]
    public async Task A_resource_policy_with_no_authorization_services_refuses()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Named("ann"));

        await Assert.ThrowsAnyAsync<Forbidden>(() => CaptainsLog.Create("ann", Token));

        Assert.Empty(await database.Context.Set<CaptainsLog>().ToListAsync(Token));
    }

    [Fact]
    public async Task IsAuthorized_answers_as_the_write_would()
    {
        await using var database = await StartDatabaseAsync();
        using var services = Policies();
        using var ambient = Ambient.Enter(services);
        CaptainsLog log;
        using (Current.UsePrincipal(Named("ann")))
        {
            log = await CaptainsLog.Create("ann", Token);
        }

        using var signedIn = Current.UsePrincipal(Named("bob", "Lamplighter"));
        var mayNote = await Current.IsAuthorized(log, nameof(CaptainsLog.Note));
        var mayLight = await Current.IsAuthorized<Lantern>(nameof(Lantern.Light));
        var mayPolish = await Current.IsAuthorized<Lantern>(nameof(Lantern.Polish));
        var isLamplighter = await Current.IsAuthorized("Keeper,Lamplighter");

        Assert.False(mayNote);
        Assert.True(mayLight);
        Assert.False(mayPolish);
        Assert.True(isLamplighter);
    }

    [Fact]
    public async Task IsAuthorized_refuses_a_name_that_is_no_write_of_the_aggregate()
    {
        await using var database = await StartDatabaseAsync();

#pragma warning disable RASK229 // the name that is no write is the point: what the analyzer stops, the call refuses too
        var refused = await Assert.ThrowsAsync<ArgumentException>(() => Current.IsAuthorized<Lantern>("Sink"));
#pragma warning restore RASK229

        Assert.Contains("Lantern has no write named 'Sink'", refused.Message, StringComparison.Ordinal);
    }

    // A lantern a keeper made, at version 0.
    private static async Task<Lantern> KeptAsync()
    {
        using var keeper = Current.UsePrincipal(Signed("Keeper"));
        return await Lantern.Create(new() { Name = "Harbour", Hours = 0 }, Token);
    }

    private static async Task<(string Name, int Hours)> StoredAsync(TestDatabase database, Guid id)
    {
        var stored = (await database.Load<Lantern>(id, Token))!;
        return (stored.Name, stored.Hours);
    }

    // The authorization services an app registers, the log's policy among them.
    private static ServiceProvider Policies() =>
        new ServiceCollection()
            .AddLogging()
            .AddAuthorizationCore(o => o.AddPolicy(nameof(KeepsCaptainsLog), p => p.Requirements.Add(new KeepsCaptainsLog())))
            .AddSingleton<IAuthorizationHandler, KeepsCaptainsLogHandler>()
            .BuildServiceProvider();

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private static ClaimsPrincipal Named(string name, string? role = null) =>
        new(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(ClaimTypes.Name, name),
                .. role is null ? Array.Empty<Claim>() : [new Claim(ClaimTypes.Role, role)],
            ],
            "Test"));

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
