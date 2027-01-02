using System.Net;
using Rask.Wasm.Authentication;

namespace Rask.Wasm.Tests.Authentication;

// Every request to the page's own origin carries the page cookie's value in the `rask-page` header, so an inside API
// answers the tab's HttpClient with no line of the app's own.
public sealed class OwnPageProofTests
{
    private static readonly Uri Origin = new("https://app.test/");

    [Fact]
    public async Task A_request_to_the_own_origin_carries_the_page_cookie_in_the_header()
    {
        var sent = await Send("https://app.test/api/orders", "a=1; rask-page=plain; b=2");

        Assert.Equal("plain", sent.Single());
    }

    [Fact]
    public async Task The_host_prefixed_cookie_wins_over_the_plain_one_wherever_it_stands()
    {
        var sent = await Send("https://app.test/api/orders", "rask-page=plain; __Host-rask-page=host");

        Assert.Equal("host", sent.Single());
    }

    [Fact]
    public async Task A_request_to_another_origin_carries_nothing()
    {
        var sent = await Send("https://elsewhere.test/api/orders", "rask-page=plain");

        Assert.Empty(sent);
    }

    [Fact]
    public async Task A_request_that_already_names_a_page_keeps_its_own_value()
    {
        var sent = await Send("https://app.test/api/orders", "rask-page=plain", already: "mine");

        Assert.Equal("mine", sent.Single());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("theme=dark; other=1")]
    [InlineData("rask-page=")]
    public async Task No_page_cookie_means_no_header(string? cookies)
    {
        var sent = await Send("https://app.test/api/orders", cookies);

        Assert.Empty(sent);
    }

    [Fact]
    public async Task A_relative_request_carries_nothing()
    {
        using var http = new HttpMessageInvoker(new OwnPageProof(Origin, () => "rask-page=plain") { InnerHandler = new Echo() });
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("api/orders", UriKind.Relative));

        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("x-seen"));
    }

    [Fact]
    public async Task Outside_a_browser_the_default_reads_no_cookie_and_adds_no_header()
    {
        using var http = new HttpClient(new OwnPageProof(Origin) { InnerHandler = new Echo() });

        using var response = await http.GetAsync(new Uri("https://app.test/api/orders"), TestContext.Current.CancellationToken);

        Assert.False(response.Headers.Contains("x-seen"));
    }

    private static async Task<IEnumerable<string>> Send(string url, string? cookies, string? already = null)
    {
        using var http = new HttpClient(new OwnPageProof(Origin, () => cookies) { InnerHandler = new Echo() });
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (already is not null)
        {
            request.Headers.Add("rask-page", already);
        }

        using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
        return response.Headers.TryGetValues("x-seen", out var values) ? values.ToList() : [];
    }

    private sealed class Echo : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            if (request.Headers.TryGetValues("rask-page", out var values))
            {
                response.Headers.Add("x-seen", values);
            }

            return Task.FromResult(response);
        }
    }
}
