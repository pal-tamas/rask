using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;
using Rask.Server.Tests.Infrastructure;
using Rask.Tests.Shared;

namespace Rask.Server.Tests.App;

/// <summary>An app's own controller beside its minimal APIs: plain ASP.NET, Rask's data inside.</summary>
[ApiController]
[Route("api/controller/terminals")]
public sealed class TerminalsController : ControllerBase
{
    /// <summary>The tenant's terminals, by name.</summary>
    /// <returns>Their names, comma-separated.</returns>
    [HttpGet]
    public async Task<string> List() => string.Join(',', await Terminal.OrderBy(t => t.Name).Select(t => t.Name));

    /// <summary>One terminal, found by its name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>Its name.</returns>
    [HttpGet("{name}")]
    public async Task<string> One(string name) => (await Terminal.Where(t => t.Name == name).First()).Name;

    /// <summary>Adds a terminal.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>"saved".</returns>
    [HttpPost]
    public async Task<string> Add([FromQuery] string name)
    {
        await Terminal.Named(name).Save();
        return "saved";
    }
}

/// <summary>
///     Rask has no HTTP layer of its own: an app's endpoints are ASP.NET minimal APIs and controllers, and inside either one
///     Rask still gives the tenant of the signed-in user (its cookie session), the data reads and writes, and a typed
///     refusal answered as a problem document — the app's own <see cref="IProblemDetailsWriter" /> first. Rask
///     intercepts none of their routes, <c>/api/…</c> included.
/// </summary>
[Collection(RaskAppCollection.Name)]
public sealed class PlainEndpointTests : IDisposable
{
    private const string Minimal = "/api/minimal/terminals";
    private const string Controller = "/api/controller/terminals";

    private readonly InMemorySqlite _database = new();

    public static TheoryData<string> Both => new() { Minimal, Controller };

    public void Dispose()
    {
        Db.Reset();
        _database.Dispose();
    }

    [Fact]
    public async Task An_app_endpoint_under_api_answers_a_plain_http_client()
    {
        using var host = await StartAsync();

        using var response = await host.Http.GetAsync("/api/x", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("x", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_app_post_under_api_answers_a_plain_http_client_with_no_page_cookie()
    {
        using var host = await StartAsync();

        using var response = await host.Http.PostAsync("/api/x", content: null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("posted", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_app_controller_under_api_answers_a_plain_http_client()
    {
        using var host = await StartAsync();
        var session = await SignInAsync(host, tenant: 7);

        var (status, body) = await SendAsync(host, HttpMethod.Get, Controller, session);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Budapest,Szeged", body);
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task An_endpoint_reads_only_the_rows_of_the_signed_in_users_tenant(string path)
    {
        using var host = await StartAsync();
        var acme = await SignInAsync(host, tenant: 7);
        var globex = await SignInAsync(host, tenant: 8);

        var acmes = await SendAsync(host, HttpMethod.Get, path, acme);
        var globexes = await SendAsync(host, HttpMethod.Get, path, globex);

        Assert.Equal("Budapest,Szeged", acmes.Body);
        Assert.Equal("Vienna", globexes.Body);
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task An_endpoint_saves_a_row_into_the_signed_in_users_tenant(string path)
    {
        using var host = await StartAsync();
        var globex = await SignInAsync(host, tenant: 8);

        var saved = await SendAsync(host, HttpMethod.Post, path + "?name=Graz", globex);
        var listed = await SendAsync(host, HttpMethod.Get, path, globex);

        Assert.Equal("saved", saved.Body);
        Assert.Equal("Graz,Vienna", listed.Body);
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task A_row_an_endpoint_does_not_find_answers_a_404_problem(string path)
    {
        using var host = await StartAsync();
        var acme = await SignInAsync(host, tenant: 7);

        var (status, body) = await SendAsync(host, HttpMethod.Get, path + "/Vienna", acme);

        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Contains("\"status\":404", body, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task A_refused_save_answers_a_422_problem_naming_its_fields(string path)
    {
        using var host = await StartAsync();
        var acme = await SignInAsync(host, tenant: 7);

        var (status, body) = await SendAsync(host, HttpMethod.Post, path + "?name=Budapest", acme);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Contains(Terminal.NameTaken, body, StringComparison.Ordinal);
        Assert.Contains("\"errors\"", body, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task A_refusal_is_written_by_the_apps_own_problem_writer_first(string path)
    {
        using var host = await StartAsync(appWriter: true);
        var acme = await SignInAsync(host, tenant: 7);

        var (status, body) = await SendAsync(host, HttpMethod.Post, path + "?name=Budapest", acme);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("taken: " + Terminal.NameTaken, body);
    }

    private async Task<RaskTestHost> StartAsync(bool appWriter = false)
    {
        var connection = _database.ConnectionString;

        var host = RaskTestHost.Create<MinimalApp>(
            configureServices: services =>
            {
                services.AddDbContextFactory<LegacyTerminalContext>(o => o.UseSqlite(connection));
                services.AddRaskData<TerminalDomainContext>(o => o.UseSqlite(connection));
                services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie();
                services.AddControllers().AddApplicationPart(typeof(TerminalsController).Assembly);
                if (appWriter)
                {
                    services.AddSingleton<IProblemDetailsWriter, LegacyWriter>();
                }
            },
            configureMiddleware: app =>
            {
                app.UseAuthentication();
                app.UseRaskData();

                var endpoints = (IEndpointRouteBuilder)app;
                endpoints.MapPost("/api/session", static async (HttpContext http, int tenant) =>
                {
                    await http.SignInAsync(Principal(tenant));
                    return "signed in";
                });
                endpoints.MapGet("/api/x", static () => "x");
                endpoints.MapPost("/api/x", static () => "posted");
                endpoints.MapGet(Minimal, static async () =>
                    string.Join(',', await Terminal.OrderBy(t => t.Name).Select(t => t.Name)));
                endpoints.MapGet(Minimal + "/{name}", static async (string name) =>
                    (await Terminal.Where(t => t.Name == name).First()).Name);
                endpoints.MapPost(Minimal, static async (string name) =>
                {
                    await Terminal.Named(name).Save();
                    return "saved";
                });
                endpoints.MapControllers();
            });

        // The app's own context owns the schema and wrote every row.
        await using var legacy = await host.Services.GetRequiredService<IDbContextFactory<LegacyTerminalContext>>()
            .CreateDbContextAsync(TestContext.Current.CancellationToken);
        await legacy.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        legacy.AddRange(
            new LegacyTerminal { Name = "Budapest", TenantId = 7 },
            new LegacyTerminal { Name = "Szeged", TenantId = 7 },
            new LegacyTerminal { Name = "Vienna", TenantId = 8 },
            new LegacyTerminal { Name = "Nowhere", TenantId = null });
        await legacy.SaveChangesAsync(TestContext.Current.CancellationToken);

        return host;
    }

    // The signed-in user's tenant is the principal's own rask:tenant claim; tenant N travels as the Guid ending in N.
    private static ClaimsPrincipal Principal(int tenant) =>
        new(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                new Claim(TenantInFlight.ClaimType, new Guid(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)tenant).ToString()),
            ],
            CookieAuthenticationDefaults.AuthenticationScheme));

    // A cookie session, as a browser holds one: the cookie the sign-in set, sent back with every request.
    private static async Task<string> SignInAsync(RaskTestHost host, int tenant)
    {
        using var response = await host.Http.PostAsync($"/api/session?tenant={tenant}", content: null, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        return string.Join("; ", response.Headers.GetValues("Set-Cookie").Select(static cookie => cookie.Split(';')[0]));
    }

    private static async Task<(HttpStatusCode Status, string Body)> SendAsync(RaskTestHost host, HttpMethod method, string path, string session)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add("Cookie", session);
        using var response = await host.Http.SendAsync(request, TestContext.Current.CancellationToken);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    // An app with a legacy answer of its own for a refused request: a 400 with a line of text.
    private sealed class LegacyWriter : IProblemDetailsWriter
    {
        public bool CanWrite(ProblemDetailsContext context) => context.ProblemDetails.Status == StatusCodes.Status422UnprocessableEntity;

        public ValueTask WriteAsync(ProblemDetailsContext context)
        {
            context.HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            return new ValueTask(context.HttpContext.Response.WriteAsync("taken: " + context.ProblemDetails.Detail));
        }
    }
}
