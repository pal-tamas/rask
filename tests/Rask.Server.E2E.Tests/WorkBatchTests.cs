using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Routing;
using Rask.Cqrs;
using Rask.Data;
using Rask.Jobs;
using Rask.Query;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Tests.Shared;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

// Inside Rask.* the bare word is the namespace; an app, outside it, writes `Jobs.Enqueue(job)` with no alias.
using Jobs = Rask.Jobs.Jobs;

/// <summary>
///     A batch its tenant shares, on real Rask.Jobs (#1368), at a desktop's width and a phone's: one press enqueues three
///     imports <c>.ByTenant()</c>; the one who pressed sees them as one group in the bell and gets one toast when the last
///     ends, a colleague in the same tenant sees the group and gets no toast, and a reader in another tenant sees nothing.
/// </summary>
/// <remarks>
///     One journey per width: the three sign in, alice presses, then each looks in the bell. How a warned job's words and
///     the bell's actions are drawn is <c>UiWorkBatchTests</c>' in <c>Rask.Ui.Tests</c>; a warning reaching its job's
///     enqueuer is <c>JobOutcomeTests</c>' in <c>Rask.Jobs.Tests</c>.
/// </remarks>
public sealed class WorkBatchTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Theory]
    [InlineData(1280, 800)]
    [InlineData(390, 844)]
    public async Task A_batch_of_three_is_one_group_with_one_toast_its_tenant_sees_and_another_tenant_does_not(int width, int height)
    {
        await using var database = new InMemorySqlite();
        var gate = new ImportGate();
        await using var host = await LiveServerHost.StartAsync<WorkBatchApp>(
            blockWebSockets: false, cookieSignIn: true,
            services: services =>
            {
                // As an app wires its data by hand: the session's scope is ambient, so its user and tenant are in flight.
                services.AddSingleton(gate).AddRaskData<WorkBatchDb>(o => o.UseSqlite(database.ConnectionString));
                services.AddRaskJobs<WorkBatchDb>(o => o.PollInterval = TimeSpan.FromMilliseconds(100));
            });
        await using (var db = await host.Services.GetRequiredService<IDbContextFactory<WorkBatchDb>>().CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        }

        var viewport = new BrowserNewContextOptions { ViewportSize = new() { Width = width, Height = height } };
        // Alice, who presses, is the journey's own page, so a failure keeps her trace; bob and carol have contexts of their own.
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", $"{nameof(WorkBatchTests)}-{width}", viewport);
        await using var bobs = await playwright.Browser.NewContextAsync(viewport);
        await using var carols = await playwright.Browser.NewContextAsync(viewport);
        var errors = new ConcurrentQueue<string>();
        var alice = await ReaderAsync(journey.Page, "alice", errors);
        var bob = await ReaderAsync(await bobs.NewPageAsync(), "bob", errors);
        var carol = await ReaderAsync(await carols.NewPageAsync(), "carol", errors);

        await journey.StepAsync("alice, bob and carol sign in through the page", async () =>
        {
            await SignInAsync(alice, host, "alice");
            await SignInAsync(bob, host, "bob");
            await SignInAsync(carol, host, "carol");
        });
        await journey.StepAsync("alice's press runs three imports that she and bob both count", async () =>
        {
            await alice.ClickAsync("#press");

            await Expect(Bell(alice).Locator("[data-ui-work-count]")).ToHaveTextAsync("3");
            await Expect(Bell(bob).Locator("[data-ui-work-count]")).ToHaveTextAsync("3");
        });
        await journey.StepAsync("once they end alice sees one warned group of three and one toast", async () =>
        {
            gate.Release();

            await alice.Locator("[data-ui-work-bell]").ClickAsync();

            await Expect(alice.Locator("[data-ui-work-flyout] [data-ui-work-batch=warned]")).ToBeVisibleAsync();
            await Expect(alice.Locator("[data-ui-work-flyout] [data-ui-work-batch]")).ToHaveCountAsync(1);
            await Expect(alice.Locator("[data-ui-work-flyout] [data-ui-work-item]")).ToHaveCountAsync(3);
            await Expect(alice.Locator("[data-ui-toast]").GetByText("3 items are done, some with a warning.")).ToHaveCountAsync(1);
        });
        await journey.StepAsync("bob, a colleague in her tenant, sees the group and gets no toast", async () =>
        {
            await bob.Locator("[data-ui-work-bell]").ClickAsync();

            await Expect(bob.Locator("[data-ui-work-flyout] [data-ui-work-batch=warned]")).ToBeVisibleAsync();
            await Expect(bob.Locator("[data-ui-toast]")).Not.ToContainTextAsync("items");
        });
        await journey.StepAsync("carol, in another tenant, sees nothing of it", async () =>
        {
            await carol.Locator("[data-ui-work-bell]").ClickAsync();

            await Expect(carol.Locator("[data-ui-work-flyout] [data-ui-work-none]")).ToBeVisibleAsync();
            await Expect(Bell(carol).Locator("[data-ui-work-count]")).ToHaveCountAsync(0);
            Assert.Empty(errors);
        });
    }

    private static ILocator Bell(IPage page) => page.Locator("header");

    // A reader's page, whose uncaught errors are kept under their name.
    private static async Task<IPage> ReaderAsync(IPage page, string who, ConcurrentQueue<string> errors)
    {
        page.PageError += (_, error) => errors.Enqueue($"{who}: {error}");
        await SlowMachine.ApplyAsync(page);
        return page;
    }

    private static async Task SignInAsync(IPage page, LiveServerHost host, string who)
    {
        await page.GotoAsync(host.BaseUrl + "/work");
        await page.ClickAsync($"#as-{who}");
        await Expect(page.Locator("#who")).ToHaveTextAsync(who);
    }
}

/// <summary>The app's own table of jobs.</summary>
public sealed class WorkBatchDb(DbContextOptions<WorkBatchDb> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.AddRaskJobs();
}

/// <summary>Holds every import until the test lets them go, so each reader sees the batch running first.</summary>
public sealed class ImportGate
{
    private readonly TaskCompletionSource _open = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Opened => _open.Task;

    public void Release() => _open.TrySetResult();
}

/// <summary>One file of a partner's load: waits for the gate, then is done — b.csv with a warning.</summary>
public sealed record ImportFile(string Name) : IJob;

public sealed class ImportFileHandler(ImportGate gate) : ICommandHandler<ImportFile>
{
    public async Task Handle(ImportFile command)
    {
        await gate.Opened.WaitAsync(Current.Cancellation);
        if (command.Name == "b.csv")
        {
            Jobs.Warn("No new rows in b.csv");
        }
    }
}

public sealed partial class WorkBatchApp : Component
{
    protected override Component? Render() => Router;
}

/// <summary>An app's header with the bell, three readers to sign in as, and the press that starts a partner's load.</summary>
[Route("/work")]
public sealed partial class WorkBatchPage(AuthSignIn auth, IUserProvider users) : Component
{
    private static readonly Guid Acme = Guid.Parse("9a3f6c55-0d4e-4a7b-b1c2-3c3c3c3c3c3c");
    private static readonly Guid Globex = Guid.Parse("c7e1d9a2-6b3f-4e8d-a5f4-4d4d4d4d4d4d");

    private static readonly Dictionary<string, (Guid User, Guid Tenant)> People = new(StringComparer.Ordinal)
    {
        ["alice"] = (Guid.Parse("0e4b6c1e-7b52-4f3c-9d2f-1a1a1a1a1a1a"), Acme),
        ["bob"] = (Guid.Parse("5d0f2a77-3c11-4b8e-8e0b-2b2b2b2b2b2b"), Acme),
        ["carol"] = (Guid.Parse("3f1e2d77-8a11-4c8e-9e0b-5e5e5e5e5e5e"), Globex),
    };

    protected override Component? HeadAssets =>
        [Markup.Title["partner loads"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override Component? Render() =>
        Div.Attributes(("data-rask-ui-document", ""))[
            Ui.Header[Ui.Spacer, Ui.WorkNotices.Actions(A.Href("/work")["All loads"])],
            Ui.Main[
                P.Id("who")[users.Current.Identity?.Name ?? "nobody"],
                People.Keys.Select(who => Button.Key(who).Id($"as-{who}").OnClick(() => SignIn(who))[$"Sign in as {who}"]),
                Button.Id("press").OnClick(Press)["Load the partner's files"]
            ],
            Ui.Toast
        ];

    private Task SignIn(string who)
    {
        var (user, tenant) = People[who];
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, who), new Claim(ClaimTypes.NameIdentifier, user.ToString()), new Claim(TenantInFlight.ClaimType, tenant.ToString())],
            LiveServerHost.CookieScheme);
        return auth.SignIn(new ClaimsPrincipal(identity), "/work", LiveServerHost.CookieScheme);
    }

    private async Task Press()
    {
        await Jobs.Enqueue([new ImportFile("a.csv"), new ImportFile("b.csv"), new ImportFile("c.csv")])
            .Shown(file => $"Import of {file.Name}")
            .ByTenant();
    }
}
