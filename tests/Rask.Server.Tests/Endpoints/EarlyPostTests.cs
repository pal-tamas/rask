using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.Endpoints;

/// <summary>A form a browser sent by itself, where the page's runtime never came: nothing of the app runs for it, and the reader is told.</summary>
public sealed class EarlyPostTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_page_takes_no_post_says_so_and_offers_itself_again()
    {
        using var host = RaskTestHost.Create<TestApp>();

        using var answer = await Post(host, "/orders/7?tab=<b>", "text/html,application/xhtml+xml");
        var said = await answer.Content.ReadAsStringAsync(Token);

        Assert.Equal((HttpStatusCode.MethodNotAllowed, "GET"), (answer.StatusCode, Assert.Single(answer.Content.Headers.Allow)));
        Assert.Contains("The page wasn&#39;t ready to take what you sent, so nothing was changed.", said, StringComparison.Ordinal);
        Assert.Contains("href=\"/orders/7?tab=%3Cb%3E\"", said, StringComparison.Ordinal);
        Assert.DoesNotContain("correct-horse", said, StringComparison.Ordinal);
        Assert.Equal(0, host.Store.Count); // no session: no component of the app was made
        Assert.Equal("nosniff", Assert.Single(answer.Headers.GetValues("X-Content-Type-Options")));
    }

    [Theory]
    [InlineData("//elsewhere.example/orders", "/elsewhere.example/orders")]
    [InlineData("///elsewhere.example", "/elsewhere.example")]
    [InlineData("/%5Celsewhere.example", "/%5Celsewhere.example")]
    public async Task Its_link_stays_on_this_host_whatever_was_asked_for(string asked, string link)
    {
        using var host = RaskTestHost.Create<TestApp>();

        using var answer = await Post(host, host.Server.BaseAddress.GetLeftPart(UriPartial.Authority) + asked, "text/html");

        Assert.Contains($"<a href=\"{link}\">", await answer.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_program_is_told_by_the_status_alone()
    {
        using var host = RaskTestHost.Create<TestApp>();

        using var answer = await Post(host, "/orders", "application/json");

        Assert.Equal(HttpStatusCode.MethodNotAllowed, answer.StatusCode);
        Assert.Equal("", await answer.Content.ReadAsStringAsync(Token));
    }

    [Fact]
    public async Task An_endpoint_of_the_apps_own_takes_its_posts()
    {
        using var host = RaskTestHost.Create<TestApp>(configureMiddleware: static app =>
            ((IEndpointRouteBuilder)app).MapPost("/{**path}", static () => Results.Text("taken")));

        using var answer = await Post(host, "/orders", "text/html");

        Assert.Equal("taken", await answer.Content.ReadAsStringAsync(Token));
    }

    private static async Task<HttpResponseMessage> Post(RaskTestHost host, string path, string accept)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new FormUrlEncodedContent([new("Name", "Ada"), new("Password", "correct-horse")]),
        };
        request.Headers.Add("Accept", accept);
        return await host.Http.SendAsync(request, Token);
    }
}
