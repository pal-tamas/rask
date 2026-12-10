using System.Buffers.Text;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Rask.Data;
using Rask.Values;
using Rask.Wire;

namespace Rask.Auth.Tests;

/// <summary>
///     The <c>/api/auth</c> endpoints over real HTTP.
/// </summary>
/// <remarks>
///     These are the contract every host that is not C# speaks — a TypeScript front end, a meta
///     framework's Node process, a WebAssembly client. Testing them through <c>TestServer</c> rather
///     than by calling the handlers keeps the parts that only exist over HTTP honest: the cookie, the
///     status codes, and the header the CSRF defence depends on.
/// </remarks>
public sealed class AuthEndpointTests
{
    private const string Password = "Password1";
    private const string Token = "test-first-run-token";

    [Fact]
    public async Task Me_answers_no_content_when_nobody_is_signed_in()
    {
        using var app = new EndpointApp();
        using var client = app.Client();

        var response = await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Registering_signs_in_and_says_who_you_are()
    {
        using var app = new EndpointApp();
        using var client = app.Client();

        var response = await Post(client, "/api/auth/register", new
        {
            email = "owner@example.com",
            password = Password,
            firstRunToken = Token,
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var me = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("owner@example.com", me.GetProperty("email").GetString());

        var roles = me.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).ToArray();
        Assert.Contains(Role.Admin.Name, roles);
    }

    [Fact]
    public async Task The_cookie_from_registering_carries_into_the_next_request()
    {
        using var app = new EndpointApp();
        using var client = app.Client();

        await Post(client, "/api/auth/register", new
        {
            email = "owner@example.com",
            password = Password,
            firstRunToken = Token,
        });

        // A separate request, authenticated only by the cookie the previous one set. This is the whole
        // mechanism the browser hosts rely on.
        var response = await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_cookie_signed_with_the_apps_key_that_names_no_session_is_not_honoured()
    {
        using var app = new EndpointApp();
        using var client = app.Client();
        var registered = await Post(client, "/api/auth/register", new { email = "owner@example.com", password = Password, firstRunToken = Token });
        var userId = (await registered.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken)).GetProperty("id").GetString()!;
        var cookie = app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(CookieAuthenticationDefaults.AuthenticationScheme);
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ClaimTypes.Name, "owner@example.com"), new Claim(ClaimTypes.Role, Role.Admin.Name)],
            CookieAuthenticationDefaults.AuthenticationScheme);
        var forged = cookie.TicketDataFormat.Protect(new AuthenticationTicket(new ClaimsPrincipal(identity), CookieAuthenticationDefaults.AuthenticationScheme));
        using var bare = app.Client();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Add("Cookie", $"{cookie.Cookie.Name}={forged}");

        var response = await bare.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains(
            response.Headers.GetValues("Set-Cookie"),
            header => header.StartsWith($"{cookie.Cookie.Name}=;", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_request_without_the_csrf_header_is_refused_and_says_which_header()
    {
        using var app = new EndpointApp();
        using var client = app.Client();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/register")
        {
            Content = JsonContent.Create(new { email = "a@example.com", password = Password }),
        };

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("MissingRequestHeader", body.GetProperty("error").GetString());
        Assert.Contains(RaskAuthDefaults.RequestHeader, body.GetProperty("message").GetString());
    }

    [Fact]
    public async Task A_wrong_password_is_a_401_carrying_the_code_and_no_detail()
    {
        using var app = new EndpointApp();
        using var client = app.Client();

        await Post(client, "/api/auth/register", new
        {
            email = "owner@example.com",
            password = Password,
            firstRunToken = Token,
        });

        var response = await Post(client, "/api/auth/login", new
        {
            email = "owner@example.com",
            password = "WrongPassword1",
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);

        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(nameof(AuthError.InvalidCredentials), body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Signing_out_takes_the_session_with_it()
    {
        using var app = new EndpointApp();
        using var client = app.Client();

        await Post(client, "/api/auth/register", new
        {
            email = "owner@example.com",
            password = Password,
            firstRunToken = Token,
        });

        var logout = await Post(client, "/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var me = await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NoContent, me.StatusCode);
    }

    /// <summary>The whole passkey round-trip over HTTP: options, register, sign out, options, sign in.</summary>
    /// <remarks>
    /// The part that only exists over HTTP is the point of testing it here: the options endpoints need the session
    /// cookie and the CSRF header, and the sign-in has to end on a cookie that the NEXT request is accepted with.
    /// </remarks>
    [Fact]
    public async Task A_passkey_registers_over_http_and_then_signs_somebody_in()
    {
        using var app = new EndpointApp();
        using var client = app.Client();

        var registered = await Post(client, "/api/auth/register", new
        {
            email = "owner@example.com",
            password = Password,
            firstRunToken = Token,
        });

        var userId = (await registered.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken)).GetProperty("id").GetString()!;
        await using (var confirming = app.NewContext())
        {
            // Only a confirmed address may add a passkey; the emailed link is not what this test is about.
            (await confirming.Set<TestUser>().SingleAsync(u => u.Email == "owner@example.com", cancellationToken: TestContext.Current.CancellationToken)).ConfirmEmail(Timestamp.Now);
            await confirming.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var options = await Post(client, "/api/auth/passkeys/register-options", null);
        Assert.Equal(HttpStatusCode.OK, options.StatusCode);

        var challenge = await options.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        var relyingPartyId = challenge.GetProperty("relyingPartyId").GetString()!;
        var origin = "https://" + relyingPartyId;

        using var authenticator = new TestAuthenticator();
        var credential = authenticator.Register(
            relyingPartyId,
            origin,
            Base64Url.DecodeFromChars(challenge.GetProperty("challenge").GetString()!),
            challenge.GetProperty("state").GetString()!,
            "Test key");

        var added = await Post(client, "/api/auth/passkeys/register", new
        {
            state = credential.State,
            name = credential.Name,
            rawId = credential.RawId,
            clientDataJson = credential.ClientDataJson,
            attestationObject = credential.AttestationObject,
            transports = credential.Transports,
        });

        Assert.Equal(HttpStatusCode.NoContent, added.StatusCode);

        await Post(client, "/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken)).StatusCode);

        var loginOptions = await Post(client, "/api/auth/passkeys/login-options", null);
        Assert.Equal(HttpStatusCode.OK, loginOptions.StatusCode);

        var loginChallenge = await loginOptions.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        authenticator.SignCount = 1;

        var assertion = authenticator.SignIn(
            relyingPartyId,
            origin,
            Base64Url.DecodeFromChars(loginChallenge.GetProperty("challenge").GetString()!),
            Guid.Parse(userId),
            loginChallenge.GetProperty("state").GetString()!);

        var signedIn = await Post(client, "/api/auth/passkeys/login", new
        {
            state = assertion.State,
            rawId = assertion.RawId,
            clientDataJson = assertion.ClientDataJson,
            authenticatorData = assertion.AuthenticatorData,
            signature = assertion.Signature,
            userHandle = assertion.UserHandle,
            remember = true,
        });

        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
        Assert.Equal(
            "owner@example.com",
            (await signedIn.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken)).GetProperty("email").GetString());

        // The cookie the sign-in set is what the next request is accepted with, exactly as for a password.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken)).StatusCode);

        // And it started a session row, so the passkey sign-in shows up on the device list like any other.
        await using var db = app.NewContext();
        Assert.True(await db.Set<Session>().AnyAsync(session => session.UserId == Guid.Parse(userId), cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Adding_a_passkey_needs_a_session()
    {
        using var app = new EndpointApp();
        using var client = app.Client();

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await Post(client, "/api/auth/passkeys/register-options", null)).StatusCode);

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await Post(client, "/api/auth/passkeys/remove", new { id = Guid.NewGuid().ToString() })).StatusCode);
    }

    /// <summary>Anonymous, because signing in is what it is for — but still behind the CSRF header.</summary>
    [Fact]
    public async Task Passkey_sign_in_options_are_anonymous_but_need_the_header()
    {
        using var app = new EndpointApp();
        using var client = app.Client();

        Assert.Equal(HttpStatusCode.OK, (await Post(client, "/api/auth/passkeys/login-options", null)).StatusCode);

        using var bare = new HttpRequestMessage(HttpMethod.Post, "/api/auth/passkeys/login-options");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(bare, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task A_bearer_token_from_signing_in_says_who_the_caller_is_without_a_cookie()
    {
        using var app = new EndpointApp(auth: o =>
        {
            o.Bearer = true;
            o.BearerSigningKey = "a-signing-key-long-enough-for-hmac-sha256!";
        });
        using var browser = app.Client();
        await Post(browser, "/api/auth/register", new { email = "owner@example.com", password = Password, firstRunToken = Token });
        using var login = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login");
        login.Headers.Add(RaskAuthDefaults.RequestHeader, "1");
        login.Headers.Add("X-Rask-Auth-Mode", "bearer");
        login.Content = JsonContent.Create(new { email = "owner@example.com", password = Password });
        var session = await (await app.Client().SendAsync(login, TestContext.Current.CancellationToken))
            .Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        using var native = app.Client();
        native.DefaultRequestHeaders.Authorization = new("Bearer", session.GetProperty("accessToken").GetString());

        var me = await native.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        var described = await me.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("owner@example.com", described.GetProperty("email").GetString());
    }

    [Fact]
    public async Task A_bearer_token_signed_with_the_apps_key_that_names_no_session_is_refused()
    {
        const string Key = "a-signing-key-long-enough-for-hmac-sha256!";
        using var app = new EndpointApp(auth: o =>
        {
            o.Bearer = true;
            o.BearerSigningKey = Key;
        });
        using var browser = app.Client();
        var registered = await Post(browser, "/api/auth/register", new { email = "owner@example.com", password = Password, firstRunToken = Token });
        var userId = (await registered.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken)).GetProperty("id").GetString()!;
        var options = new AuthOptions { Bearer = true, BearerSigningKey = Key };
        var forged = BearerTokens.Issue(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ClaimTypes.Role, Role.Admin.Name)], "test")),
            options,
            TimeProvider.System);
        using var native = app.Client();
        native.DefaultRequestHeaders.Authorization = new("Bearer", forged);

        var me = await native.GetAsync("/api/auth/me", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, me.StatusCode);
    }

    private static async Task<HttpResponseMessage> Post(HttpClient client, string path, object? body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add(RaskAuthDefaults.RequestHeader, "1");

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Signing_in_starts_a_session_row_and_signing_out_ends_it()
    {
        using var app = new EndpointApp();
        using var client = app.Client();

        await RegisterOwnerAsync(client);
        Assert.Equal(1, await ActiveSessionsAsync(app));

        var logout = await Post(client, "/api/auth/logout", new { });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        Assert.Equal(0, await ActiveSessionsAsync(app));
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/api/auth/me", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Signing_in_again_over_a_live_cookie_ends_the_session_it_named()
    {
        using var app = new EndpointApp();
        using var client = app.Client();
        await RegisterOwnerAsync(client);

        var again = await Post(client, "/api/auth/login", new { email = "owner@example.com", password = Password });

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(1, await ActiveSessionsAsync(app));
    }

    [Fact]
    public async Task Signing_out_other_devices_signs_them_out_on_their_next_request()
    {
        using var app = new EndpointApp();
        using var laptop = app.Client();
        using var phone = app.Client();

        await RegisterOwnerAsync(laptop);
        var login = await Post(phone, "/api/auth/login", new { email = "owner@example.com", password = Password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await phone.GetAsync("/api/auth/me", TestContext.Current.CancellationToken)).StatusCode);

        var others = await Post(laptop, "/api/auth/logout-other-devices", new { });
        Assert.Equal(HttpStatusCode.NoContent, others.StatusCode);

        // The phone still holds its cookie, and it is no longer honoured.
        Assert.Equal(HttpStatusCode.NoContent, (await phone.GetAsync("/api/auth/me", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await laptop.GetAsync("/api/auth/me", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Remember_me_is_what_makes_the_cookie_outlive_the_browser()
    {
        using var app = new EndpointApp();
        using var client = app.Client();
        await RegisterOwnerAsync(client);

        var forgetting = await Post(app.Client(), "/api/auth/login", new { email = "owner@example.com", password = Password, remember = false });
        var remembering = await Post(app.Client(), "/api/auth/login", new { email = "owner@example.com", password = Password, remember = true });

        Assert.DoesNotContain("expires=", SetCookie(forgetting), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=", SetCookie(remembering), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Too_many_wrong_passwords_answer_429_so_a_client_can_say_wait()
    {
        using var app = new EndpointApp();
        using var client = app.Client();
        await RegisterOwnerAsync(client);

        using var guesser = app.Client();
        for (var i = 0; i < 3; i++)
        {
            await Post(guesser, "/api/auth/login", new { email = "owner@example.com", password = "WrongPassword1" });
        }

        var response = await Post(guesser, "/api/auth/login", new { email = "owner@example.com", password = Password });

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(nameof(AuthError.TooManyAttempts), body.GetProperty("error").GetString());
    }

    private static async Task RegisterOwnerAsync(HttpClient client)
    {
        var response = await Post(client, "/api/auth/register", new
        {
            email = "owner@example.com",
            password = Password,
            firstRunToken = Token,
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<int> ActiveSessionsAsync(EndpointApp app)
    {
        // An ended session keeps its row, its ExpiresAt moved to the moment it ended.
        await using var db = app.NewContext();
        var now = Timestamp.At(Clock.Now);
        return await db.Set<Session>().CountAsync(s => s.ExpiresAt > now);
    }

    private static string SetCookie(HttpResponseMessage response) =>
        string.Join("; ", response.Headers.TryGetValues("Set-Cookie", out var values) ? values : []);

    private static readonly Action<AuthOptions> WithBearer = o =>
    {
        o.Bearer = true;
        o.BearerSigningKey = "a-signing-key-long-enough-for-hmac-sha256!";
    };

    [Fact]
    public async Task An_outside_client_signs_in_at_the_external_route_for_a_token_and_no_cookie()
    {
        using var app = new EndpointApp(auth: WithBearer);
        using var browser = app.Client();
        await RegisterOwnerAsync(browser);
        using var outside = app.Client();

        var response = await outside.PostAsJsonAsync(
            "/external/api/auth", new { email = "owner@example.com", password = Password }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        var session = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(string.IsNullOrEmpty(session.GetProperty("accessToken").GetString()));
    }

    [Fact]
    public async Task A_wrong_password_at_the_external_route_is_a_401_with_no_token()
    {
        using var app = new EndpointApp(auth: WithBearer);
        using var browser = app.Client();
        await RegisterOwnerAsync(browser);
        using var outside = app.Client();

        var response = await outside.PostAsJsonAsync(
            "/external/api/auth", new { email = "owner@example.com", password = "WrongPassword1" }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Too_many_wrong_passwords_at_the_external_route_answer_429()
    {
        using var app = new EndpointApp(auth: WithBearer);
        using var browser = app.Client();
        await RegisterOwnerAsync(browser);
        using var outside = app.Client();
        for (var i = 0; i < 3; i++)
        {
            await outside.PostAsJsonAsync(
                "/external/api/auth", new { email = "owner@example.com", password = "WrongPassword1" }, TestContext.Current.CancellationToken);
        }

        var response = await outside.PostAsJsonAsync(
            "/external/api/auth", new { email = "owner@example.com", password = Password }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task An_app_that_signs_in_with_cookies_only_has_no_external_sign_in_route()
    {
        using var app = new EndpointApp();
        using var outside = app.Client();

        var response = await outside.PostAsJsonAsync(
            "/external/api/auth", new { email = "owner@example.com", password = Password }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
