using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Tests.Shared;
using Rask.Wire;

namespace Rask.Auth.Tests;

/// <summary>
/// <see cref="AuthOptions.ExpireDailyAt" />: every session — cookie, row and bearer token — ends at a time of day on the
/// wall clock of <c>Clock.Zone</c>, and nothing slides it past.
/// </summary>
public sealed class ExpireDailyAtTests
{
    private const string Password = "Password1";
    private const string Owner = "owner@example.com";
    private const string Key = "a-signing-key-long-enough-for-hmac-sha256!";

    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    private static readonly TimeOnly Midnight = new(0, 0);

    // 2040-12-07 23:50 in Budapest (UTC+1), and the midnight that follows it. In the future on purpose: the test client's
    // cookie container drops a cookie whose expiry is past on the REAL clock, whatever the app's clock says.
    private static readonly DateTimeOffset TenToMidnight = new(2040, 12, 7, 22, 50, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset NextMidnight = new(2040, 12, 7, 23, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_session_signed_in_at_ten_to_midnight_is_over_at_midnight()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        var clock = new ManualClock(TenToMidnight);
        await using var harness = await ClaimedAsync(o => o.ExpireDailyAt = Midnight, clock);
        var sessionId = await Sessions(harness).StartAsync(await OwnerIdAsync(harness), null, null, persistent: true, Cancel);

        var expires = await ExpiresAsync(harness, sessionId);
        clock.Advance(TimeSpan.FromMinutes(9));
        var beforeMidnight = await Sessions(harness).ResumeAsync(sessionId, Cancel);
        clock.Advance(TimeSpan.FromMinutes(1));
        var atMidnight = await Sessions(harness).ResumeAsync(sessionId, Cancel);

        Assert.Equal(NextMidnight, expires);
        Assert.NotNull(beforeMidnight);
        Assert.Null(atMidnight);
    }

    [Fact]
    public async Task A_session_in_use_slides_up_to_midnight_and_not_past_it()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        var clock = new ManualClock(new DateTimeOffset(2040, 12, 7, 21, 0, 0, TimeSpan.Zero));
        await using var harness = await ClaimedAsync(
            o =>
            {
                o.ExpireTimeSpan = TimeSpan.FromHours(1);
                o.ExpireDailyAt = Midnight;
            },
            clock);
        var sessionId = await Sessions(harness).StartAsync(await OwnerIdAsync(harness), null, null, persistent: false, Cancel);
        var expiries = new List<DateTimeOffset>();

        // Used every 20 minutes from 22:00 to 23:40: each use slides it an hour, but no further than midnight.
        for (var i = 0; i < 5; i++)
        {
            clock.Advance(TimeSpan.FromMinutes(20));
            await Sessions(harness).ResumeAsync(sessionId, Cancel);
            expiries.Add(await ExpiresAsync(harness, sessionId));
        }
        clock.Advance(TimeSpan.FromMinutes(20));
        var afterMidnight = await Sessions(harness).ResumeAsync(sessionId, Cancel);

        Assert.Equal(new DateTimeOffset(2040, 12, 7, 22, 20, 0, TimeSpan.Zero), expiries[0]);
        Assert.Equal(NextMidnight, expiries[^1]);
        Assert.All(expiries, e => Assert.True(e <= NextMidnight, $"{e} is past midnight"));
        Assert.Null(afterMidnight);
    }

    [Fact]
    public async Task A_session_started_before_the_setting_is_brought_under_it_at_its_next_use()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        var clock = new ManualClock(new DateTimeOffset(2040, 12, 7, 20, 0, 0, TimeSpan.Zero));
        await using var harness = await ClaimedAsync(configure: null, clock);
        var sessionId = await Sessions(harness).StartAsync(await OwnerIdAsync(harness), null, null, persistent: true, Cancel);
        var fortnight = await ExpiresAsync(harness, sessionId);

        harness.Services.GetRequiredService<AuthOptions>().ExpireDailyAt = Midnight;
        clock.Advance(TimeSpan.FromMinutes(5));
        await Sessions(harness).ResumeAsync(sessionId, Cancel);

        Assert.True(fortnight > NextMidnight);
        Assert.Equal(NextMidnight, await ExpiresAsync(harness, sessionId));
    }

    // 2026-03-29 in Budapest the clock jumps from 02:00 to 03:00 (+1 → +2); 2026-10-25 it goes back from 03:00 to 02:00.
    [Theory]
    [InlineData("2026-03-28T22:50:00Z", "00:00", "2026-03-28T23:00:00Z")] // midnight before the jump: +1
    [InlineData("2026-03-29T08:00:00Z", "00:00", "2026-03-29T22:00:00Z")] // midnight after it: +2
    [InlineData("2026-03-28T23:30:00Z", "02:30", "2026-03-29T01:00:00Z")] // skipped: when the clock jumps past it, 03:00
    [InlineData("2026-10-25T00:00:00Z", "02:30", "2026-10-25T00:30:00Z")] // shown twice: the first time, +2
    [InlineData("2026-10-25T00:45:00Z", "02:30", "2026-10-26T01:30:00Z")] // the first is past: not the repeat, tomorrow's
    public async Task A_day_the_clock_changes_ends_sessions_at_the_moment_its_wall_clock_says(string at, string time, string ends)
    {
        using var zone = AmbientClock.UseZone(Budapest);
        var clock = new ManualClock(DateTimeOffset.Parse(at, CultureInfo.InvariantCulture));
        await using var harness = await ClaimedAsync(o => o.ExpireDailyAt = TimeOnly.Parse(time, CultureInfo.InvariantCulture), clock);

        var sessionId = await Sessions(harness).StartAsync(await OwnerIdAsync(harness), null, null, persistent: false, Cancel);

        Assert.Equal(DateTimeOffset.Parse(ends, CultureInfo.InvariantCulture), await ExpiresAsync(harness, sessionId));
    }

    [Fact]
    public async Task A_bearer_token_issued_at_ten_to_midnight_ends_at_midnight_with_its_session()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        var clock = new ManualClock(TenToMidnight);
        await using var harness = await ClaimedAsync(
            o =>
            {
                o.Bearer = true;
                o.BearerSigningKey = Key;
                o.BearerLifetime = TimeSpan.FromHours(1);
                o.ExpireDailyAt = Midnight;
            },
            clock);

        var issue = await harness.Services.GetRequiredService<IBearerSignIn>().SignIn(Owner, Password, "203.0.113.7", Cancel);
        var token = new JwtSecurityTokenHandler().ReadJwtToken(issue.Token);
        var sessionId = Guid.Parse(token.Claims.Single(c => c.Type == "sid").Value);
        var rowExpires = await ExpiresAsync(harness, sessionId);
        clock.Advance(TimeSpan.FromMinutes(10));
        var atMidnight = await Sessions(harness).ResumeForTokenAsync(sessionId, Cancel);

        Assert.Equal(NextMidnight, issue.ExpiresAt);
        Assert.Equal(NextMidnight.UtcDateTime, token.ValidTo);
        Assert.Equal(NextMidnight, rowExpires);
        Assert.Null(atMidnight);
    }

    [Fact]
    public async Task The_login_endpoint_s_cookie_and_bearer_token_end_at_midnight()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        var clock = new ManualClock(TenToMidnight);
        using var app = new EndpointApp(
            services: s => s.AddSingleton<TimeProvider>(clock),
            auth: o =>
            {
                o.Bearer = true;
                o.BearerSigningKey = Key;
                o.ExpireDailyAt = Midnight;
            },
            flowContext: true);
        using var browser = app.Client();
        using var registered = await PostAsync(
            browser, AuthApi.Register, new { email = Owner, password = Password, firstRunToken = EndpointApp.Token });

        using var remembered = await PostAsync(browser, AuthApi.Login, new { email = Owner, password = Password, remember = true });
        using var withToken = await PostAsync(app.Client(), AuthApi.Login, new { email = Owner, password = Password }, bearer: true);
        var body = await withToken.Content.ReadFromJsonAsync<JsonElement>(Cancel);
        clock.Advance(TimeSpan.FromMinutes(9));
        using var beforeMidnight = await browser.GetAsync(AuthApi.DefaultPrefix + AuthApi.Me, Cancel);
        clock.Advance(TimeSpan.FromMinutes(1));
        using var atMidnight = await browser.GetAsync(AuthApi.DefaultPrefix + AuthApi.Me, Cancel);

        Assert.Equal(HttpStatusCode.OK, registered.StatusCode);
        Assert.Contains("expires=Fri, 07 Dec 2040 23:00:00 GMT", SetCookie(remembered), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(600, body.GetProperty("expiresIn").GetInt32());
        Assert.Equal(HttpStatusCode.OK, beforeMidnight.StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, atMidnight.StatusCode);
    }

    [Fact]
    public void The_daily_expiry_is_off_by_default()
    {
        var options = new AuthOptions();

        var expires = options.ExpiresAt(TenToMidnight, TimeSpan.FromDays(14));

        Assert.Null(options.ExpireDailyAt);
        Assert.Equal(TenToMidnight + TimeSpan.FromDays(14), expires);
    }

    private static IAuthSessions Sessions(AuthHarness harness) => harness.Services.GetRequiredService<IAuthSessions>();

    private static async Task<Guid> OwnerIdAsync(AuthHarness harness) => (await harness.UserAsync(Owner))!.Id;

    private static async Task<DateTimeOffset> ExpiresAsync(AuthHarness harness, Guid sessionId)
    {
        await using var db = harness.NewContext();
        var expires = await db.Set<Session>().Where(s => s.Id == sessionId).Select(s => s.ExpiresAt).SingleAsync(Cancel);
        return expires.Utc;
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string route, object body, bool bearer = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, AuthApi.DefaultPrefix + route)
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.Add(RaskAuthDefaults.RequestHeader, "1");
        if (bearer)
        {
            request.Headers.Add(AuthApi.AuthModeHeader, AuthApi.BearerMode);
        }

        return await client.SendAsync(request, Cancel);
    }

    private static string SetCookie(HttpResponseMessage response) =>
        string.Join("; ", response.Headers.TryGetValues("Set-Cookie", out var values) ? values : []);

    private static async Task<AuthHarness> ClaimedAsync(Action<AuthOptions>? configure, TimeProvider clock)
    {
        var harness = new AuthHarness(configure, clock: clock);
        await harness.StartAsync();
        var claimed = await harness.Services.GetRequiredService<IAccountFlows>()
            .RegisterAsync(Owner, Password, AuthHarness.FirstRunTokenValue, client: null, Cancel);
        Assert.True(claimed.Result.Succeeded, $"{claimed.Result.Error} {claimed.Result.Message}");

        return harness;
    }
}
