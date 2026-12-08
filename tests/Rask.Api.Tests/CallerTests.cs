using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Api.Tests;

/// <summary>
///     Who may call an API, decided by its address, over real Kestrel: under <c>/external/</c> anyone, any other API only
///     the app's own page — the page cookie a page response set, echoed in the <c>rask-page</c> header, from the app's
///     origin — and 404 for everyone else. A controller and an <see cref="Api" /> class are asked the same.
/// </summary>
public sealed class CallerTests
{
    public static TheoryData<string> Inside => new() { "/api/inside-class", "/api/inside-controller" };

    public static TheoryData<string> Outside => new() { "/external/api/outside-class", "/external/api/outside-controller" };

    [Theory]
    [MemberData(nameof(Inside))]
    public async Task An_inside_api_answers_the_app_s_own_page(string path)
    {
        await using var app = await StartAsync();
        using var page = await OwnPageAsync(app);

        using var response = await page.Client.SendAsync(page.Request(HttpMethod.Get, path), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Inside))]
    public async Task An_inside_api_answers_a_bare_client_404(string path)
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = Address(app) };

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [MemberData(nameof(Inside))]
    public async Task A_caller_claiming_to_be_the_server_itself_is_still_turned_away(string path)
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = Address(app) };
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Forwarded-For", "127.0.0.1");
        request.Headers.Add("X-Real-IP", "127.0.0.1");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Inside))]
    public async Task The_page_cookie_without_its_echo_opens_nothing(string path)
    {
        await using var app = await StartAsync();
        using var page = await OwnPageAsync(app);
        using var request = page.Request(HttpMethod.Get, path);
        request.Headers.Remove("rask-page");

        using var response = await page.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Inside))]
    public async Task Another_site_s_page_is_refused_even_with_the_cookie_and_its_echo(string path)
    {
        await using var app = await StartAsync();
        using var page = await OwnPageAsync(app);
        using var request = page.Request(HttpMethod.Get, path);
        request.Headers.Remove("Origin");
        request.Headers.Remove("Sec-Fetch-Site");
        request.Headers.Add("Origin", "https://evil.example");
        request.Headers.Add("Sec-Fetch-Site", "cross-site");

        using var response = await page.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Outside))]
    public async Task An_outside_api_answers_a_bare_client(string path)
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = Address(app) };

        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task An_External_class_under_an_inside_address_answers_a_bare_client()
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = Address(app) };
        using var body = new StringContent("{\"name\":\"hansa\"}", Encoding.UTF8, "application/json");

        using var response = await client.PostAsync("/api/hansa-sign-in", body, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("\"token for hansa\"", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("/api/things/7", HttpStatusCode.OK)]           // the [External] class
    [InlineData("/api/things/special", HttpStatusCode.NotFound)] // an inside class of the same shape
    public async Task External_opens_its_own_class_and_no_inside_one_of_the_same_shape(string path, HttpStatusCode expected)
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = Address(app) };
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("X-Forwarded-For", "127.0.0.1");
        request.Headers.Add("X-Real-IP", "127.0.0.1");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task The_inside_class_beside_an_External_one_still_answers_the_own_page()
    {
        await using var app = await StartAsync();
        using var page = await OwnPageAsync(app);

        using var response = await page.Client.SendAsync(page.Request(HttpMethod.Get, "/api/things/special"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("\"special\"", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task External_on_one_class_opens_no_other_inside_address()
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = Address(app) };
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/inside-class");
        request.Headers.Add("X-Forwarded-For", "127.0.0.1");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task A_page_hands_the_browser_the_cookie_its_script_echoes()
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = Address(app) };

        using var response = await client.GetAsync("/page", TestContext.Current.CancellationToken);

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith("rask-page=", cookie, StringComparison.Ordinal);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("httponly", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task IsRaskApi_and_IsExternalApi_say_what_the_address_is()
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = Address(app) };

        var outside = await client.GetStringAsync("/external/api/where", TestContext.Current.CancellationToken);
        var page = await client.GetStringAsync("/where", TestContext.Current.CancellationToken);

        Assert.Equal("api:True external:True", outside);
        Assert.Equal("api:False external:False", page);
    }

    internal static async Task<WebApplication> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ApplicationName = typeof(CallerTests).Assembly.GetName().Name });
        builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
        builder.Services.AddRaskApi(o => o.Controllers = true);
        var app = builder.Build();
        app.MapRaskApi();
        app.MapGet("/page", () => Results.Content("<!DOCTYPE html><p>the page</p>", "text/html"));
        app.MapGet("/{**where}", (HttpContext c) => $"api:{c.IsRaskApi()} external:{c.IsExternalApi()}");
        app.MapGet("/external/api/where", (HttpContext c) => $"api:{c.IsRaskApi()} external:{c.IsExternalApi()}");
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    internal static Uri Address(WebApplication app) =>
        new(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First());

    // What a browser on a page this host served holds: the cookie the page response set, and the origin it is on.
    internal static async Task<OwnPage> OwnPageAsync(WebApplication app)
    {
        var handler = new HttpClientHandler { UseCookies = true };
        var client = new HttpClient(handler) { BaseAddress = Address(app) };
        using var response = await client.GetAsync("/page", TestContext.Current.CancellationToken);
        var cookie = handler.CookieContainer.GetCookies(client.BaseAddress!)["rask-page"]!.Value;
        return new OwnPage(client, cookie, client.BaseAddress!.GetLeftPart(UriPartial.Authority));
    }

    internal sealed class OwnPage(HttpClient client, string cookie, string origin) : IDisposable
    {
        public HttpClient Client { get; } = client;

        public HttpRequestMessage Request(HttpMethod method, string path, string? json = null)
        {
            var request = new HttpRequestMessage(method, path);
            request.Headers.Add("rask-page", cookie);
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Sec-Fetch-Site", "same-origin");
            if (json is not null)
            {
                request.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }

            return request;
        }

        public void Dispose() => Client.Dispose();
    }
}

/// <summary>An inside API, as a class.</summary>
[Route("/api/inside-class")]
public sealed class InsideClass : Api
{
    /// <summary>Answers.</summary>
    /// <returns>A word.</returns>
    public string Query() => "inside";
}

/// <summary>An outside API, as a class.</summary>
[Route("/external/api/outside-class")]
[Microsoft.AspNetCore.Authorization.AllowAnonymous]
public sealed class OutsideClass : Api
{
    /// <summary>Answers.</summary>
    /// <returns>A word.</returns>
    public string Query() => "outside";
}

/// <summary>An inside API, as a controller.</summary>
[ApiController]
[Route("api/inside-controller")]
public sealed class InsideController : ControllerBase
{
    /// <summary>Answers.</summary>
    /// <returns>A word.</returns>
    [HttpGet]
    public string Get() => "inside";
}

/// <summary>An outside API, as a controller.</summary>
[ApiController]
[Route("external/api/outside-controller")]
public sealed class OutsideController : ControllerBase
{
    /// <summary>Answers.</summary>
    /// <returns>A word.</returns>
    [HttpGet]
    public string Get() => "outside";
}

/// <summary>An address a program outside already calls, kept as it is: the one explicit exception.</summary>
[Route("/api/hansa-sign-in")]
[External]
[Microsoft.AspNetCore.Authorization.AllowAnonymous]
public sealed class HansaSignIn : Api
{
    /// <summary>Who signs in.</summary>
    public string Name { get; set; } = "";

    /// <summary>Signs in.</summary>
    /// <returns>A token.</returns>
    public string Create() => "token for " + Name;
}

/// <summary>An external class whose route has a token.</summary>
[Route("/api/things/{Id}")]
[External]
[Microsoft.AspNetCore.Authorization.AllowAnonymous]
public sealed class Thing : Api
{
    /// <summary>The thing.</summary>
    public string Id { get; set; } = "";

    /// <summary>Answers.</summary>
    /// <returns>The thing's id.</returns>
    public string Query() => Id;
}

/// <summary>An inside class with the external one's shape, and more specific: routing prefers it.</summary>
[Route("/api/things/special")]
public sealed class SpecialThing : Api
{
    /// <summary>Answers.</summary>
    /// <returns>A word.</returns>
    public string Query() => "special";
}
