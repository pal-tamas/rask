using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Cqrs;
using Rask.Data;
using Rask.Jobs;

namespace Rask.Auth.Tests;

/// <summary>Session rows: the thing a sign-in cookie points at, and what ending a session deletes.</summary>
public sealed class SessionTests
{
    private const string Password = "Password1";
    private const string Owner = "owner@example.com";

    [Fact]
    public async Task A_started_session_resumes_as_its_user_with_its_roles_and_its_id()
    {
        await using var harness = await ClaimedAsync();
        var owner = (await harness.UserAsync(Owner))!;

        var sessionId = await Sessions(harness).StartAsync(owner.Id, "10.0.0.1", "test-agent", persistent: true, cancellationToken: TestContext.Current.CancellationToken);
        var principal = await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken);

        Assert.NotNull(principal);
        Assert.Equal(owner.Id.ToString(), principal.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(Owner, principal.Identity!.Name);
        Assert.True(principal.IsInRole(Role.Admin.Name));
        Assert.Equal(sessionId.ToString(), principal.FindFirstValue("sid"));

        await using var db = harness.NewContext();
        var row = await db.Set<Session>().SingleAsync(s => s.Id == sessionId, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("10.0.0.1", row.IpAddress);
        Assert.Equal("test-agent", row.UserAgent);
        Assert.True(row.Persistent);
    }

    [Fact]
    public async Task An_ended_session_does_not_resume()
    {
        await using var harness = await ClaimedAsync();
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, persistent: false, cancellationToken: TestContext.Current.CancellationToken);

        await Sessions(harness).EndAsync(sessionId, TestContext.Current.CancellationToken);

        Assert.Null(await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken));

        // Soft-deleted, like every aggregate: the row is still there for a device list to say "signed out".
        await using var db = harness.NewContext();
        Assert.NotNull(await db.Set<Session>().IgnoreQueryFilters().SingleAsync(s => s.Id == sessionId, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Ending_every_other_session_keeps_the_one_asking()
    {
        await using var harness = await ClaimedAsync();
        var owner = (await harness.UserAsync(Owner))!;
        var sessions = Sessions(harness);

        var here = await sessions.StartAsync(owner.Id, null, "laptop", false, TestContext.Current.CancellationToken);
        var phone = await sessions.StartAsync(owner.Id, null, "phone", false, TestContext.Current.CancellationToken);
        var tablet = await sessions.StartAsync(owner.Id, null, "tablet", false, TestContext.Current.CancellationToken);

        Assert.Equal(2, await sessions.EndAllAsync(owner.Id, except: here, cancellationToken: TestContext.Current.CancellationToken));

        Assert.NotNull(await sessions.ResumeAsync(here, TestContext.Current.CancellationToken));
        Assert.Null(await sessions.ResumeAsync(phone, TestContext.Current.CancellationToken));
        Assert.Null(await sessions.ResumeAsync(tablet, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_session_left_unused_past_its_lifetime_does_not_resume()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero));
        await using var harness = await ClaimedAsync(o => o.ExpireTimeSpan = TimeSpan.FromHours(1), clock);
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, false, TestContext.Current.CancellationToken);

        clock.Advance(TimeSpan.FromHours(2));

        Assert.Null(await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_session_in_use_slides_its_expiry_forward()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero));
        await using var harness = await ClaimedAsync(o => o.ExpireTimeSpan = TimeSpan.FromHours(1), clock);
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, false, TestContext.Current.CancellationToken);

        // Used every 50 minutes for three hours: each use lands inside the hour the last one granted.
        for (var i = 0; i < 4; i++)
        {
            clock.Advance(TimeSpan.FromMinutes(50));
            Assert.NotNull(await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task A_deleted_user_s_sessions_do_not_resume()
    {
        await using var harness = await ClaimedAsync();
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, false, TestContext.Current.CancellationToken);

        await using (var db = harness.NewContext())
        {
            db.Remove(await db.Set<TestUser>().SingleAsync(u => u.Id == owner.Id, cancellationToken: TestContext.Current.CancellationToken));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Null(await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_prune_keeps_an_ended_session_for_a_day_and_runs_hourly()
    {
        // The sweep before it deleted every ended row at once, so one that ran late removed a session a device list was
        // still meant to show as signed out; the prune keeps the day's grace.
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        using var ambient = AmbientClock.Use(clock);
        await using var harness = await ClaimedAsync(clock: clock, extraServices: s =>
        {
            s.AddRaskCqrs();
            s.AddRaskData<AuthDbContext>();
            s.AddRaskJobs<AuthDbContext>();
        });
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, persistent: false, cancellationToken: TestContext.Current.CancellationToken);
        await Sessions(harness).EndAsync(sessionId, TestContext.Current.CancellationToken);

        await BatteryPrune.Run(harness.Services, "Session", TestContext.Current.CancellationToken);
        var keptForADay = await RowExistsAsync(harness, sessionId);
        clock.Advance(TimeSpan.FromDays(1) + TimeSpan.FromMinutes(1));
        await BatteryPrune.Run(harness.Services, "Session", TestContext.Current.CancellationToken);

        Assert.True(keptForADay);
        Assert.False(await RowExistsAsync(harness, sessionId));
        Assert.Equal(("every 1h", TimeSpan.FromDays(1)), (BatteryPrune.Of(harness.Services, "Session").Schedule!.ToString(), BatteryPrune.Of(harness.Services, "Session").Keep));
    }

    // The row is read; only building an identical principal from it is saved, and the page's own check then costs nothing.
    [Fact]
    public async Task A_live_page_is_handed_back_the_principal_it_holds_while_its_user_s_row_says_the_same()
    {
        await using var harness = await ClaimedAsync();
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, false, TestContext.Current.CancellationToken);
        var held = (await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken))!;

        var asked = await Sessions(harness).RevalidateAsync(sessionId, held, used: true, TestContext.Current.CancellationToken);

        Assert.Same(held, asked);
    }

    [Fact]
    public async Task A_live_page_is_handed_another_principal_at_once_when_a_role_was_taken_away()
    {
        await using var harness = await ClaimedAsync();
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, false, TestContext.Current.CancellationToken);
        var held = (await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken))!;

        await using (var db = harness.NewContext())
        {
            var user = await db.Set<TestUser>().SingleAsync(u => u.Id == owner.Id, TestContext.Current.CancellationToken);
            foreach (var role in user.Roles.ToArray())
            {
                user.RevokeRole(new Role(role));
            }

            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var asked = await Sessions(harness).RevalidateAsync(sessionId, held, used: true, TestContext.Current.CancellationToken);

        Assert.NotSame(held, asked);
        Assert.Empty(asked!.FindAll(ClaimTypes.Role));
    }

    [Fact]
    public async Task A_live_page_is_told_nobody_at_once_when_its_session_was_ended()
    {
        await using var harness = await ClaimedAsync();
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, false, TestContext.Current.CancellationToken);
        var held = (await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken))!;

        await Sessions(harness).EndAllAsync(owner.Id, cancellationToken: TestContext.Current.CancellationToken);
        var asked = await Sessions(harness).RevalidateAsync(sessionId, held, used: true, TestContext.Current.CancellationToken);

        Assert.Null(asked);
    }

    // A page with a clock on it repaints for ever. That is not its user using it.
    [Fact]
    public async Task A_question_nobody_s_action_is_behind_does_not_slide_the_session_and_a_reader_s_does()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 9, 15, 12, 0, 0, TimeSpan.Zero));
        await using var harness = await ClaimedAsync(o => o.ExpireTimeSpan = TimeSpan.FromHours(1), clock);
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, false, TestContext.Current.CancellationToken);
        var held = (await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken))!;
        var started = await ExpiresAsync(harness, sessionId);

        clock.Advance(TimeSpan.FromMinutes(30));
        await Sessions(harness).RevalidateAsync(sessionId, held, used: false, TestContext.Current.CancellationToken);
        var afterAPush = await ExpiresAsync(harness, sessionId);
        await Sessions(harness).RevalidateAsync(sessionId, held, used: true, TestContext.Current.CancellationToken);
        var afterAnAction = await ExpiresAsync(harness, sessionId);

        Assert.Equal(started, afterAPush);
        Assert.Equal(started + TimeSpan.FromMinutes(30), afterAnAction);
    }

    // 2026-10-25 in Budapest: the clock goes back from 03:00 to 02:00, so 00:30Z and 01:30Z both read 02:30 on the
    // wall. A session started at each keeps its own instant through the database, and stores it as the UTC it always did.
    [Fact]
    public async Task Sessions_started_in_the_repeated_autumn_hour_keep_their_own_instants()
    {
        using var zone = AmbientClock.UseZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest"));
        var first = new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero);
        var clock = new ManualClock(first);
        await using var harness = await ClaimedAsync(o => o.ExpireTimeSpan = TimeSpan.FromHours(1), clock);
        var owner = (await harness.UserAsync(Owner))!;

        var before = await Sessions(harness).StartAsync(owner.Id, null, "before", false, TestContext.Current.CancellationToken);
        clock.Advance(TimeSpan.FromHours(1));
        var after = await Sessions(harness).StartAsync(owner.Id, null, "after", false, TestContext.Current.CancellationToken);
        await using var db = harness.NewContext();
        var rows = await db.Set<Session>().Where(s => s.Id == before || s.Id == after).ToListAsync(TestContext.Current.CancellationToken);
        var earlier = rows.Single(s => s.Id == before);
        var later = rows.Single(s => s.Id == after);
        var stored = await db.Database
            .SqlQueryRaw<string>("SELECT \"LastSeenAt\" AS \"Value\" FROM \"auth_sessions\" ORDER BY \"LastSeenAt\"")
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal((first, first.AddHours(1)), (earlier.LastSeenAt.Utc, later.LastSeenAt.Utc));
        Assert.Equal((first.AddHours(1), first.AddHours(2)), (earlier.ExpiresAt.Utc, later.ExpiresAt.Utc));
        Assert.Equal(earlier.LastSeenAt.LocalIn(Clock.Zone), later.LastSeenAt.LocalIn(Clock.Zone));
        Assert.True(later.LastSeenAt > earlier.LastSeenAt);
        Assert.Equal(["2026-10-25 00:30:00", "2026-10-25 01:30:00"], stored);
    }

    private static async Task<DateTimeOffset> ExpiresAsync(AuthHarness harness, Guid sessionId)
    {
        await using var db = harness.NewContext();
        var expires = await db.Set<Session>().Where(s => s.Id == sessionId).Select(s => s.ExpiresAt).SingleAsync(TestContext.Current.CancellationToken);
        return expires.Utc;
    }

    private static async Task<bool> RowExistsAsync(AuthHarness harness, Guid sessionId)
    {
        await using var db = harness.NewContext();
        return await db.Set<Session>().IgnoreQueryFilters().AnyAsync(s => s.Id == sessionId);
    }

    // Nothing is remembered between two resumes: a live page asks before every event, and what it is told is the row.
    [Fact]
    public async Task A_role_taken_away_is_gone_from_the_very_next_resume()
    {
        await using var harness = await ClaimedAsync();
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, false, TestContext.Current.CancellationToken);
        var before = await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken);

        await using (var db = harness.NewContext())
        {
            var user = await db.Set<TestUser>().SingleAsync(u => u.Id == owner.Id, TestContext.Current.CancellationToken);
            foreach (var role in user.Roles.ToArray())
            {
                user.RevokeRole(new Role(role));
            }

            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var after = await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken);

        Assert.NotEmpty(before!.FindAll(ClaimTypes.Role));
        Assert.Empty(after!.FindAll(ClaimTypes.Role));
    }

    [Fact]
    public async Task A_session_ended_through_another_replica_s_store_is_not_resumed_by_the_next_call()
    {
        await using var harness = await ClaimedAsync();
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, false, TestContext.Current.CancellationToken);
        var before = await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken);

        // Another replica ended it: the row is gone from the table, and this process was told nothing.
        await using (var db = harness.NewContext())
        {
            db.Remove(await db.Set<Session>().SingleAsync(s => s.Id == sessionId, TestContext.Current.CancellationToken));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var after = await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken);

        Assert.NotNull(before);
        Assert.Null(after);
    }

    [Fact]
    public async Task A_claim_the_user_gives_for_itself_is_on_the_principal_a_sign_in_issues()
    {
        await using var harness = await ClaimedAsync();
        await WearAsync(harness, "legacy_id", "42");
        using var scope = harness.NewScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>();

        var outcome = await accounts.ValidateAsync(Owner, Password, client: null, TestContext.Current.CancellationToken);

        Assert.Equal("42", outcome.Principal!.FindFirstValue("legacy_id"));
    }

    [Fact]
    public async Task A_claim_the_user_gives_for_itself_survives_a_session_being_loaded_again()
    {
        await using var harness = await ClaimedAsync();
        await WearAsync(harness, "legacy_id", "42");
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, persistent: false, cancellationToken: TestContext.Current.CancellationToken);

        var loaded = await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken);
        var again = await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken);

        Assert.Equal("42", loaded!.FindFirstValue("legacy_id"));
        Assert.Equal("42", again!.FindFirstValue("legacy_id"));
    }

    [Fact]
    public async Task A_user_with_no_claims_of_its_own_carries_only_what_the_account_issues()
    {
        await using var harness = await ClaimedAsync();
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, persistent: false, cancellationToken: TestContext.Current.CancellationToken);

        var principal = await Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken);

        Assert.All(principal!.Claims, claim => Assert.True(AuthPrincipal.Issues(claim.Type), claim.Type));
    }

    [Theory]
    [InlineData(ClaimTypes.Role)]
    [InlineData(ClaimTypes.NameIdentifier)]
    [InlineData("sid")]
    [InlineData("rask:tenant")]
    public async Task A_claim_the_account_issues_itself_is_not_the_users_to_give(string type)
    {
        await using var harness = await ClaimedAsync();
        await WearAsync(harness, type, "admin");
        var owner = (await harness.UserAsync(Owner))!;
        var sessionId = await Sessions(harness).StartAsync(owner.Id, null, null, persistent: false, cancellationToken: TestContext.Current.CancellationToken);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Sessions(harness).ResumeAsync(sessionId, TestContext.Current.CancellationToken));

        Assert.Contains(type, refusal.Message, StringComparison.Ordinal);
    }

    private static async Task WearAsync(AuthHarness harness, string type, string value)
    {
        await using var db = harness.NewContext();
        var owner = await db.Set<TestUser>().SingleAsync(u => u.Email == Owner, TestContext.Current.CancellationToken);
        owner.Wear(type, value);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static IAuthSessions Sessions(AuthHarness harness) =>
        harness.Services.GetRequiredService<IAuthSessions>();

    private static async Task<AuthHarness> ClaimedAsync(
        Action<AuthOptions>? configure = null, TimeProvider? clock = null, Action<IServiceCollection>? extraServices = null)
    {
        var harness = new AuthHarness(configure, clock: clock, extraServices: extraServices);
        await harness.StartAsync();

        using var scope = harness.NewScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>();
        var owner = await accounts.RegisterAsync(Owner, Password, AuthHarness.FirstRunTokenValue, client: null);
        Assert.True(owner.Result.Succeeded, $"harness setup failed: {owner.Result.Error}");

        return harness;
    }
}
