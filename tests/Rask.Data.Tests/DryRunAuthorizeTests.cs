#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Testing;

namespace Rask.Data.Tests;

using static Rask.Markup;

/// <summary>
///     A dry run — what a form asks as a field is left, and <c>DryRunX(…)</c> — asks the entry's <c>[Authorize]</c> as the entry
///     does, first: whoever may not write is told that alone, and nothing of the rows the answer would tell of.
/// </summary>
public sealed class DryRunAuthorizeTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_form_whose_reader_lost_the_role_meanwhile_no_longer_says_a_name_is_taken_and_is_shut()
    {
        await using var database = await StartDatabaseAsync();
        Rendered page;
        string asKeeper;
        using (Current.UsePrincipal(Named("ann", "Keeper")))
        {
            await Beacon.Create(new() { Name = "Harbour", Light = 1 }, Token);
            await Beacon.Create(new() { Name = "Pier", Light = 1 }, Token);
            page = Rendered.Render(new BeaconForm());
            await page.On("#name").Change("Harbour");
            asKeeper = page.Html;
        }

        using var demoted = Current.UsePrincipal(Named("ann", "Sailor"));
        await page.On("#name").Change("Pier");
        var other = page.Html;
        await page.On("#name").Change("Harbour");

        Assert.Contains("already", asKeeper, StringComparison.Ordinal);
        Assert.DoesNotContain("already", other, StringComparison.Ordinal);
        Assert.DoesNotContain("already", page.Html, StringComparison.Ordinal);
        Assert.Contains("<fieldset disabled", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_form_assertion_that_nobody_admitted_is_signed_in_for_says_so()
    {
        await using var database = await StartDatabaseAsync();
        using var sailor = Current.UsePrincipal(Named("ann", "Sailor"));

        var error = await Assert.ThrowsAsync<FormAssertionException>(() => Test.FormShows<Beacon.CreateRequest>(m => m.Name, "Harbour", "Taken."));

        Assert.EndsWith("may not run the entry the form is over: sign in a user who may.", error.Message, StringComparison.Ordinal);
    }

    // The policy is the row's to ask, so the form is drawn open; what it asks as a field is left tells nothing either.
    [Fact]
    public async Task A_form_over_a_row_its_policy_keeps_from_the_reader_says_nothing_of_the_other_rows()
    {
        await using var database = await StartDatabaseAsync();
        using var services = Policies();
        using var ambient = Ambient.Enter(services);
        var (hers, _) = await CuttersAsync();
        using var other = Current.UsePrincipal(Named("bob"));
        var page = Rendered.Render(new CutterForm(hers));
        await page.Settled();

        await page.On("#name").Change("Swift");

        Assert.DoesNotContain("already", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_dry_run_of_a_write_the_role_does_not_admit_is_refused_as_the_write_is()
    {
        await using var database = await StartDatabaseAsync();
        Guid id;
        using (Current.UsePrincipal(Named("ann", "Keeper")))
        {
            id = (await Beacon.Create(new() { Name = "Harbour", Light = 0 }, Token)).Id;
            Assert.Equal(Beacon.Dark, Assert.Single(await Beacon.DryRunDim(id, Token)).Message);
        }

        using var sailor = Current.UsePrincipal(Named("bob", "Sailor"));

        await Assert.ThrowsAnyAsync<Forbidden>(() => Beacon.DryRunDim(id, Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => Beacon.DryRunDim(id, new RowVersion(1), Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => Beacon.DryRunDelete(id, Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => Beacon.DryRunDelete(id, new RowVersion(1), Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => Beacon.DryRunDelete(Guid.NewGuid(), Token));
    }

    [Fact]
    public async Task A_dry_run_asks_the_policy_of_the_row_before_it_tells_what_the_row_says()
    {
        await using var database = await StartDatabaseAsync();
        using var services = Policies();
        using var ambient = Ambient.Enter(services);
        var (hers, _) = await CuttersAsync();
        using (Current.UsePrincipal(Named("ann")))
        {
            Assert.Equal(Cutter.Aground, Assert.Single(await Cutter.DryRunSail(hers, Token)).Message);
        }

        using var bob = Current.UsePrincipal(Named("bob"));

        await Assert.ThrowsAnyAsync<Forbidden>(() => Cutter.DryRunSail(hers, Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => Cutter.DryRunDelete(hers, Token));
    }

    // Refused as stale, a write says what the row as it now stands would refuse: to its own master alone.
    [Fact]
    public async Task A_stale_write_over_a_row_the_policy_keeps_tells_its_caller_only_that()
    {
        await using var database = await StartDatabaseAsync();
        using var services = Policies();
        using var ambient = Ambient.Enter(services);
        var (hers, _) = await CuttersAsync();
        using (Current.UsePrincipal(Named("ann")))
        {
            Assert.Equal(Cutter.Aground, (await Assert.ThrowsAsync<Stale>(() => Cutter.Sail(hers, new RowVersion(1), Token))).Sentence);
        }

        using var bob = Current.UsePrincipal(Named("bob"));

        await Assert.ThrowsAnyAsync<Forbidden>(() => Cutter.Sail(hers, new RowVersion(1), Token));
        await Assert.ThrowsAnyAsync<Forbidden>(() => Cutter.Delete(hers, new RowVersion(1), Token));
    }

    // Pressed over many on a page that showed the row before it changed: the row is refused for the policy, and for nothing it says.
    [Fact]
    public async Task A_step_on_many_names_a_stale_row_the_policy_keeps_for_the_policy_alone()
    {
        await using var database = await StartDatabaseAsync();
        using var services = Policies();
        using var ambient = Ambient.Enter(services);
        var (hers, _) = await CuttersAsync();
        using var bob = Current.UsePrincipal(Named("bob"));
        using var page = ShownWritesTests.ShownPage.Use(ShownWritesTests.ShownPage.Showing(hers, new RowVersion(1)));

        var refused = await Assert.ThrowsAsync<RowsRefused<Guid>>(() => Cutter.Sail([hers], Token));

        Assert.IsAssignableFrom<Forbidden>(Assert.Single(refused.Rows).Refusal);
        Assert.DoesNotContain(Cutter.Aground, refused.Message, StringComparison.Ordinal);
    }

    // Ann's cutter, stranded at version 2, and Bob's.
    private static async Task<(Guid Hers, Guid His)> CuttersAsync()
    {
        using var ann = Current.UsePrincipal(Named("ann"));
        var hers = await Cutter.Create(new() { Name = "Sirius", Master = "ann", IsAground = false }, Token);
        await Cutter.Strand(hers.Id, Token);
        using var bob = Current.UsePrincipal(Named("bob"));
        return (hers.Id, (await Cutter.Create(new() { Name = "Swift", Master = "bob", IsAground = false }, Token)).Id);
    }

    private sealed class BeaconForm : Rask.Core.Component
    {
        private readonly Beacon.CreateRequest _beacon = new() { Name = "", Light = 1 };

        protected override Rask.Core.Component? Render() =>
            Form.Model(_beacon).OnSubmit(r => Beacon.Create(r))[
                Input.Bind(() => _beacon.Name).Id("name"), Validation.Message.Template(static messages => P[messages[0]]).For(() => _beacon.Name)];
    }

    private sealed class CutterForm(Guid id) : Rask.Core.Component
    {
        private Rask.Core.Query<Cutter.UpdateRequest> Request => Query(() => Cutter.UpdateRequest.Of(id));

        protected override Rask.Core.Component? Render() =>
            Form.Model(Request).OnSubmit(r => Cutter.Update(id, r))[r => [Input.Bind(() => r.Name).Id("name"), Validation.Message.Template(static messages => P[messages[0]]).For(() => r.Name)]];
    }

    private static ServiceProvider Policies() =>
        new ServiceCollection()
            .AddLogging()
            .AddAuthorizationCore(static o => o.AddPolicy(nameof(MastersCutter), static p => p.Requirements.Add(new MastersCutter())))
            .AddSingleton<IAuthorizationHandler, MastersCutterHandler>()
            .BuildServiceProvider();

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
