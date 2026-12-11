using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Rask.Auth;
using Rask.Data;
using Rask.Server.Tests.Infrastructure;
using Rask.Wire;

namespace Rask.Server.Tests.Authentication;

/// <summary>
///     <c>TenantChoiceOptions.Cookie</c>: an app with its own sign-in keeps an administrator's tenant choice in Rask's
///     protected <c>rask-tenant</c> cookie, read back on every request as the <c>rask:tenant</c> claim while the rules
///     still let them choose and the app still knows the tenant.
/// </summary>
public sealed class TenantChoiceCookieTests
{
    private static readonly Guid Acme = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

    [Fact]
    public async Task A_choice_is_written_to_a_protected_session_cookie_and_read_back_as_the_tenant_claim()
    {
        using var host = Host();

        var chosen = await ChooseAsync(host, Acme.ToString(), HeaderUser.Admin);
        var cookie = CookieOf(chosen);
        var tenant = await TenantAsync(host, HeaderUser.Admin, cookie);

        Assert.Equal(HttpStatusCode.NoContent, chosen.StatusCode);
        Assert.Equal("no-store", chosen.Headers.CacheControl?.ToString());
        var written = SetCookie(chosen);
        Assert.Contains("path=/", written, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", written, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", written, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", written, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expires", written, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Acme.ToString(), written, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Acme.ToString(), tenant);
    }

    [Fact]
    public async Task A_cookie_written_in_another_sign_in_names_no_tenant()
    {
        using var host = Host();
        var cookie = CookieOf(await ChooseAsync(host, Acme.ToString(), HeaderUser.Admin));

        var tenant = await TenantAsync(host, HeaderUser.Admin, cookie, signIn: "another-session");

        Assert.Equal("none", tenant);
    }

    [Fact]
    public async Task A_user_whose_role_was_removed_reads_no_tenant_from_the_cookie()
    {
        using var host = Host();
        var cookie = CookieOf(await ChooseAsync(host, Acme.ToString(), HeaderUser.Admin));

        var tenant = await TenantAsync(host, HeaderUser.Member, cookie);

        Assert.Equal("none", tenant);
    }

    [Fact]
    public async Task A_user_who_belongs_to_a_tenant_is_refused_and_reads_none_from_a_cookie()
    {
        using var host = Host(o => o.BelongsToTenant = user => user.HasClaim(c => c.Type == HeaderUser.OwnTenant));
        var cookie = CookieOf(await ChooseAsync(host, Acme.ToString(), HeaderUser.Admin));

        var refused = await ChooseAsync(host, Acme.ToString(), HeaderUser.AdminOfOwnTenant);
        var tenant = await TenantAsync(host, HeaderUser.AdminOfOwnTenant, cookie);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.False(refused.Headers.Contains("Set-Cookie"));
        Assert.Equal("none", tenant);
    }

    [Fact]
    public async Task An_id_the_app_does_not_know_is_refused_without_a_cookie()
    {
        using var host = Host();

        var response = await ChooseAsync(host, Guid.NewGuid().ToString(), HeaderUser.Admin);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task A_tenant_the_app_no_longer_knows_is_not_read_from_the_cookie()
    {
        var known = new HashSet<Guid> { Acme };
        using var host = Host(known: known);
        var cookie = CookieOf(await ChooseAsync(host, Acme.ToString(), HeaderUser.Admin));

        known.Clear();
        var tenant = await TenantAsync(host, HeaderUser.Admin, cookie);

        Assert.Equal("none", tenant);
    }

    [Fact]
    public async Task A_choice_another_site_sends_is_refused_without_a_cookie()
    {
        using var host = Host();

        var response = await ChooseAsync(host, Acme.ToString(), HeaderUser.Admin, fetchSite: "cross-site");

        // Another site is not the app's own page, and an inside API answers it as it answers anyone outside: 404.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Leaving_deletes_the_cookie()
    {
        using var host = Host();
        await ChooseAsync(host, Acme.ToString(), HeaderUser.Admin);

        var left = await ChooseAsync(host, tenant: null, HeaderUser.Admin);

        Assert.Equal(HttpStatusCode.NoContent, left.StatusCode);
        var deleted = SetCookie(left);
        Assert.StartsWith("rask-tenant=;", deleted, StringComparison.Ordinal);
        Assert.Contains("expires=Thu, 01 Jan 1970", deleted, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_cookie_somebody_altered_is_ignored()
    {
        using var host = Host();
        var cookie = CookieOf(await ChooseAsync(host, Acme.ToString(), HeaderUser.Admin));

        var tampered = cookie[..^4] + (cookie.EndsWith("AAAA", StringComparison.Ordinal) ? "BBBB" : "AAAA");
        var tenant = await TenantAsync(host, HeaderUser.Admin, tampered);

        Assert.Equal("none", tenant);
    }

    [Fact]
    public async Task The_numbered_overload_without_on_chosen_hands_find_the_number()
    {
        var asked = new List<long>();
        using var host = RaskTestHost.Create<SignInTestApp>(
            Authentication,
            app => Who(Endpoints(app)).MapRaskTenantChoice(
                (long number, HttpContext _) =>
                {
                    asked.Add(number);
                    return Task.FromResult<object?>(number == 42 ? new object() : null);
                },
                o => o.Cookie(HeaderUser.SignInOf)));

        var cookie = CookieOf(await ChooseAsync(host, "42", HeaderUser.Admin));
        var tenant = await TenantAsync(host, HeaderUser.Admin, cookie);

        Assert.Equal([42L, 42L], asked);
        Assert.NotEqual("none", tenant);
    }

    [Fact]
    public void Without_on_chosen_a_choice_that_names_no_sign_in_refuses_to_start()
    {
        var refused = Assert.ThrowsAny<Exception>(() => RaskTestHost.Create<SignInTestApp>(
            Authentication,
            app => Endpoints(app).MapRaskTenantChoice(
                (Guid _, HttpContext _) => Task.FromResult<object?>(null),
                o => o.Role = Role.Admin)));

        Assert.Contains("o.Cookie(", Unwrap(refused).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Mapping_it_beside_Rask_Auth_s_own_sign_in_refuses_to_start()
    {
        var refused = Assert.ThrowsAny<Exception>(() => RaskTestHost.Create<SignInTestApp>(
            services =>
            {
                Authentication(services);
                services.AddScoped<IAccounts>(_ => throw new NotSupportedException());
            },
            app => Endpoints(app).MapRaskTenantChoice(
                (Guid _, HttpContext _) => Task.FromResult<object?>(null),
                o => o.Cookie(HeaderUser.SignInOf))));

        Assert.Equal(
            "Rask.Auth keeps the choice on its session; MapRaskTenantChoice is for an app that signs its users in itself.",
            Unwrap(refused).Message);
    }

    private static Exception Unwrap(Exception refused) =>
        refused is AggregateException { InnerException: { } inner } ? inner : refused;

    private static RaskTestHost Host(Action<TenantChoiceOptions>? configure = null, HashSet<Guid>? known = null)
    {
        known ??= [Acme];
        return RaskTestHost.Create<SignInTestApp>(
            Authentication,
            app => Who(Endpoints(app)).MapRaskTenantChoice(
                (Guid id, HttpContext _) => Task.FromResult<object?>(known.Contains(id) ? id : null),
                o =>
                {
                    o.Cookie(HeaderUser.SignInOf);
                    configure?.Invoke(o);
                }));
    }

    private static void Authentication(IServiceCollection services)
    {
        services.AddAuthentication(HeaderUser.Scheme)
            .AddScheme<AuthenticationSchemeOptions, HeaderUser>(HeaderUser.Scheme, configureOptions: null);
        services.AddAuthorization();
    }

    private static IEndpointRouteBuilder Endpoints(IApplicationBuilder app)
    {
        app.UseAuthentication();
        app.UseAuthorization();
        return (IEndpointRouteBuilder)app;
    }

    // What the request's principal acts in: the tenant claim, or "none".
    private static IEndpointRouteBuilder Who(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/who", context => context.Response.WriteAsync(
            context.User.FindFirst(TenantInFlight.ClaimType)?.Value ?? "none"));
        return endpoints;
    }

    private static async Task<HttpResponseMessage> ChooseAsync(
        RaskTestHost host, string? tenant, string user, string fetchSite = "same-origin")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/tenant")
        {
            Content = JsonContent.Create(new ActInTenantRequest(tenant)),
        };
        request.Headers.Add(AuthApi.RequestHeader, "1");
        request.Headers.Add("Sec-Fetch-Site", fetchSite);
        request.FromOwnPage();
        request.Headers.Add(HeaderUser.Header, user);
        request.Headers.Add(HeaderUser.SignInHeader, "session-1");
        return await host.Http.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<string> TenantAsync(RaskTestHost host, string user, string cookie, string signIn = "session-1")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/who");
        request.Headers.Add(HeaderUser.Header, user);
        request.Headers.Add(HeaderUser.SignInHeader, signIn);
        request.Headers.Add("Cookie", "rask-tenant=" + cookie);
        var response = await host.Http.SendAsync(request, TestContext.Current.CancellationToken);
        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    private static string SetCookie(HttpResponseMessage response) =>
        Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith("rask-tenant=", StringComparison.Ordinal));

    private static string CookieOf(HttpResponseMessage response) => SetCookie(response).Split(';')[0]["rask-tenant=".Length..];

    /// <summary>The app's own sign-in: a header names the user, another the sign-in (its session id).</summary>
    private sealed class HeaderUser(
        IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string Scheme = "AppSignIn";
        public const string Header = "X-Test-User";
        public const string SignInHeader = "X-Test-SignIn";
        public const string OwnTenant = "own-tenant";
        public const string Admin = "admin";
        public const string Member = "member";
        public const string AdminOfOwnTenant = "admin-of-own-tenant";

        public static string? SignInOf(ClaimsPrincipal user) => user.FindFirst("sid")?.Value;

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (Request.Headers[Header].ToString() is not { Length: > 0 } user)
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            List<Claim> claims = [new(ClaimTypes.Name, user), new("sid", Request.Headers[SignInHeader].ToString())];
            if (user != Member)
            {
                claims.Add(new Claim(ClaimTypes.Role, "admin"));
            }

            if (user == AdminOfOwnTenant)
            {
                claims.Add(new Claim(OwnTenant, "7"));
            }

            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme)));
        }
    }
}
