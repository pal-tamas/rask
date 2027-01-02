using System.Net;
using Rask.Core;
using Rask.Core.Http;
using Rask.Core.Routing;
using Rask.Server.Tests.Infrastructure;

#pragma warning disable RASK019 // test-infra apps predate framework-managed <head>

namespace Rask.Server.Tests.Endpoints;

// The framework answers 404 for a path that fell through and 500 for a render that faulted. Neither
// helps /products/9999: it matches a real route, renders an ordinary "no such product" page, and
// tells every cache and crawler it is fine. Only the page knows.
public class PageResponseTests
{
    [Fact]
    public async Task A_status_set_from_OnMount_shapes_the_response()
    {
        using var host = RaskTestHost.Create<StatusApp>();

        var response = await host.Http.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        // The page still renders — a soft 404 is still a page, not an empty body.
        Assert.Contains("no-such-product", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_set_status_loses_to_a_faulted_render()
    {
        // A page that threw does not get to claim it succeeded, and the error document is what is
        // actually being served.
        using var host = RaskTestHost.Create<StatusThenThrowApp>();

        var response = await host.Http.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task A_form_over_a_record_that_is_not_there_answers_404_and_the_page_says_so_with_no_key_of_it()
    {
        using var host = RaskTestHost.Create<MissingRecordApp>();

        var response = await host.Http.GetAsync("/", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("It is not there any more.", body, StringComparison.Ordinal);
        Assert.Contains("the list", body, StringComparison.Ordinal);
        Assert.DoesNotContain(MissingRecordApp.Key, body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_form_over_a_record_that_is_there_answers_200()
    {
        using var host = RaskTestHost.Create<StoredRecordApp>();

        var response = await host.Http.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Navigating_during_the_initial_render_answers_a_real_redirect()
    {
        // The same NavigateTo a handler would call. On the first render the host turns it into a
        // 302 — one response instead of a whole page the client immediately navigates away from,
        // and one a crawler and a cache both understand.
        using var host = RaskTestHost.Create<RedirectApp>();

        var response = await host.Http.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/somewhere-else", response.Headers.Location?.ToString());
        Assert.Empty(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Navigating_during_the_initial_render_keeps_no_session_behind()
    {
        // Nothing will ever connect to a page that redirected, so holding a DI scope and a
        // component tree for it is pure waste.
        using var host = RaskTestHost.Create<RedirectApp>();

        await host.Http.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(0, host.Store.Count);
    }

    [Fact]
    public async Task A_redirect_is_never_cacheable()
    {
        // One computed from runtime state — a flag, a tenant, an experiment — that a browser
        // pinned would be unrecoverable without changing the URL.
        using var host = RaskTestHost.Create<RedirectApp>();

        var response = await host.Http.GetAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public void Setting_the_status_outside_the_initial_render_throws()
    {
        var page = new Rask.Server.Http.ServerPageResponse();

        var ex = Assert.Throws<InvalidOperationException>(() => page.SetStatus(404));

        // The message has to say why, because the failure mode it replaces — a status silently
        // dropped because the response was already sent — is invisible.
        Assert.Contains("initial server render", ex.Message);
    }

    [Fact]
    public void Setting_a_status_outside_the_HTTP_range_throws()
    {
        var page = new Rask.Server.Http.ServerPageResponse
        {
            Phase = Rask.Server.Http.PageResponsePhase.Initial
        };

        Assert.Throws<ArgumentOutOfRangeException>(() => page.SetStatus(100));
    }
}

public sealed partial class StatusApp(IPageResponse response) : Component
{
    protected override Component? HeadAssets => Title["status"];

    protected override Task OnMount()
    {
        response.SetStatus(404);
        return Task.CompletedTask;
    }

    protected override Component? Render() => Div["no-such-product"];
}

public sealed partial class StatusThenThrowApp(IPageResponse response) : Component
{
    protected override Component? HeadAssets => Title["status-throw"];

    protected override Task OnMount()
    {
        response.SetStatus(200);
        return Task.CompletedTask;
    }

    protected override Component? Render() => throw new InvalidOperationException("boom");
}

public sealed partial class RedirectApp : Component
{
    protected override Component? HeadAssets => Title["redirect"];

    protected override Task OnMount()
    {
        Go.To("/somewhere-else");
        return Task.CompletedTask;
    }

    protected override Component? Render() => Div["should-not-be-served"];
}

/// <summary>What an entry's request is to the form that edits it.</summary>
public sealed class StoredNote
{
    /// <summary>The note's text.</summary>
    public string? Text { get; set; }
}

/// <summary>A list with a form beside it over a record nobody has: the page stays and says so.</summary>
public sealed partial class MissingRecordApp : Component
{
    internal const string Key = "7f3a90";

    private Query<StoredNote> Model => Query(static () =>
        Task.FromException<StoredNote>(new RowMissing("No such note.") { Logged = "No such note: " + Key + "." }));

    protected override Component? Render() =>
    [
        Markup.P["the list"],
        Rask.Old.Ui.Form.Model(Model)[r => [Input.Bind(() => r.Text)]]
    ];
}

/// <summary>The same page over a record that is there.</summary>
public sealed partial class StoredRecordApp : Component
{
    private Query<StoredNote> Model => Query(static () => Task.FromResult(new StoredNote { Text = "Stored" }));

    protected override Component? Render() => Form.Model(Model)[r => [Input.Bind(() => r.Text)]];
}
