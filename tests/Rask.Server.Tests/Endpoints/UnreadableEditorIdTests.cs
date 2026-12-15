using System.Net;
using System.Net.Http.Headers;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.Tests.Infrastructure;

#pragma warning disable RASK019 // test-infra app predates framework-managed <head>

namespace Rask.Server.Tests.Endpoints;

// An editor at /crew/{id}/edit reads its id as the page renders and throws the aggregate's NotFound for one it cannot read
// (not-a-guid). That is an address nothing answers, like any other: the app's not-found page, not a problem document.
public class UnreadableEditorIdTests
{
    [Fact]
    public async Task A_browser_asking_for_an_edit_address_with_an_unreadable_id_gets_the_not_found_page()
    {
        using var host = RaskTestHost.Create<RoutedTestApp>();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/ssr-404-probe/crew/not-a-guid/edit");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));

        var response = await host.Http.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("data-rask-root=\"", body);
        Assert.Contains(">Back to home</a>", body, StringComparison.Ordinal);
        Assert.DoesNotContain("rask-error-boundary", body, StringComparison.Ordinal);
        Assert.DoesNotContain("crew-editor", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_readable_id_still_draws_the_editor()
    {
        using var host = RaskTestHost.Create<RoutedTestApp>();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/ssr-404-probe/crew/" + Guid.Empty + "/edit");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));

        var response = await host.Http.SendAsync(request, TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("crew-editor", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_live_navigation_to_an_edit_address_with_an_unreadable_id_shows_the_not_found_page()
    {
        await using var fixture = await ConnectedSession.Connect<RoutedTestApp>();

        await fixture.Ws.SendJsonAsync(
            new { type = "navigate", path = "/ssr-404-probe/crew/not-a-guid/edit", query = "" }, ct: TestContext.Current.CancellationToken);
        var reply = await fixture.Ws.ReceiveTextAsync();

        Assert.Contains("Back to home", reply, StringComparison.Ordinal);
        Assert.DoesNotContain("crew-editor", reply, StringComparison.Ordinal);
    }
}

// The list page that draws an editor: the editor's own address is /crew/{EditorId}/edit.
[Route("/ssr-404-probe/crew/{EditorId}/edit")]
public sealed partial class Ssr404CrewEditPage : Component
{
    public string? EditorId { get; set; }

    protected override Component? Render() => new Ssr404CrewEditor { Id = EditorId };
}

// What the generated editor does with the address's id as it renders.
public sealed partial class Ssr404CrewEditor : Component
{
    public string? Id { get; set; }

    protected override Component? Render() =>
        Guid.TryParse(Id, out _) ? Div.Id("crew-editor")["editor"] : throw new RowMissing($"No such crew member: {Id}.");
}
