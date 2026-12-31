using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;
using Rask.Core.Routing;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated chain entries

namespace Rask.Core.Tests.Live;

// Rendering a whole document with no host and no browser — which is what an app with no server needs
// at publish time. A standalone WASM app currently ships its boot shell to every visitor and every
// crawler: a spinner and the word "Loading", because the real markup does not exist until several
// megabytes of runtime have downloaded.
public class RaskPrerenderTests
{
    [Fact]
    public async Task It_renders_a_whole_document()
    {
        var result = await RaskPrerender.RenderDocument(
            new PlainPage(), Services(), TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken);

        // The shell the hosts compose, not just the component's own markup.
        Assert.Contains("<!doctype html>", result.Html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<body", result.Html, StringComparison.Ordinal);
        Assert.Contains("hello", result.Html, StringComparison.Ordinal);
        Assert.False(result.Faulted);
        Assert.False(result.TimedOut);
    }

    [Fact]
    public async Task It_waits_for_data_the_page_loads_on_mount()
    {
        // The entire reason this goes through the wave loop. Rendering once would write the placeholder
        // — which is exactly the "Loading…" a crawler sees today, in a different costume.
        var result = await RaskPrerender.RenderDocument(
            new AsyncPage(), Services(), TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("loaded", result.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("loading", result.Html, StringComparison.Ordinal);
        Assert.False(result.TimedOut);
    }

    [Fact]
    public async Task A_page_that_throws_is_reported_rather_than_returned_as_if_it_were_the_page()
    {
        // The root boundary catches it and renders a perfectly ordinary error document, so a caller
        // that writes the HTML blindly publishes an error page under the route's own name — and nothing
        // at build time would say so. Faulted is how it says so.
        var result = await RaskPrerender.RenderDocument(
            new ThrowingPage(), Services(), TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Faulted);
        Assert.NotEmpty(result.Html);
    }

    [Fact]
    public async Task A_faulted_page_says_what_threw()
    {
        // Faulted alone is enough to REFUSE the render and not enough to fix it. A build-time pass has
        // no browser console and no request log, so without the exception a page the pass declined to
        // write is a URL that ships as an empty boot shell for a reason nobody can name — which is
        // exactly how sixteen of this repo's own twenty routes went unwritten while the publish stayed
        // green.
        var result = await RaskPrerender.RenderDocument(
            new ThrowingPage(), Services(), TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result.Error);
        Assert.IsType<InvalidOperationException>(result.Error);
        Assert.Equal("boom", result.Error!.Message);
    }

    [Fact]
    public async Task What_a_page_does_once_it_is_painted_waits_for_a_browser()
    {
        // Drawn twice, because what it loads arrives later: an exception of the first drawing's hooks would be on the second.
        var loads = new TaskCompletionSource();
        var page = new BrowserPage(loads.Task);

        var rendering = RaskPrerender.RenderDocument(
            page, Services(), TimeSpan.FromSeconds(30), cancellationToken: TestContext.Current.CancellationToken);
        loads.SetResult();
        var result = await rendering;

        Assert.False(result.Faulted, result.Error?.Message);
        Assert.Contains("loaded", result.Html, StringComparison.Ordinal);
        Assert.Equal(0, page.Painted);
    }

    [Fact]
    public async Task A_page_that_renders_carries_no_error()
    {
        // The other half, so Error cannot become "always populated" and quietly stop meaning anything.
        var result = await RaskPrerender.RenderDocument(
            new PlainPage(), Services(), TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.Faulted);
        Assert.Null(result.Error);
    }

    [Fact]
    public async Task Work_that_never_settles_is_reported_rather_than_waited_for_forever()
    {
        // Same trap: the markup that comes back is the placeholder. Baking that is worse than not
        // prerendering the route at all, because it looks prerendered.
        var result = await RaskPrerender.RenderDocument(
            new NeverSettlesPage(), Services(), TimeSpan.FromMilliseconds(150), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.TimedOut);
        Assert.Contains("still-loading", result.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_route_comes_from_the_provider()
    {
        // Which page this renders is the caller's decision: it holds the route table, so it seeds the
        // route. The prerenderer does not guess how routes are enumerated.
        var services = Services();
        services.GetRequiredService<RouteState>().Path = "/seeded";

        var result = await RaskPrerender.RenderDocument(
            new RouteEchoPage(services.GetRequiredService<RouteState>()), services, TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("/seeded", result.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_plan_keeps_routes_whose_every_segment_is_a_literal()
    {
        using var routes = RouteTable.Isolate(withTheProcess: true);

        routes.Replace(nameof(The_plan_keeps_routes_whose_every_segment_is_a_literal), [
            new RouteRegistration(typeof(PlainPage), "/", null),
            new RouteRegistration(typeof(PlainPage), "/about", null),
            new RouteRegistration(typeof(PlainPage), "/guides/intro", null),
        ]);

        var plan = RaskPrerender.PlanRoutes();

        Assert.Contains("/", plan.Paths);
        Assert.Contains("/about", plan.Paths);
        Assert.Contains("/guides/intro", plan.Paths);
    }

    [Fact]
    public void The_plan_REPORTS_what_it_cannot_prerender_rather_than_dropping_it()
    {
        // The point of Skipped being a field rather than a log line. A parameterised route cannot be
        // enumerated without knowing the values, and a catch-all is a 404 page at best — but a pass
        // that quietly covered only the static half would read as though it had covered everything.
        using var routes = RouteTable.Isolate(withTheProcess: true);

        routes.Replace(nameof(The_plan_REPORTS_what_it_cannot_prerender_rather_than_dropping_it), [
            new RouteRegistration(typeof(PlainPage), "/products/{id}", null),
            new RouteRegistration(typeof(PlainPage), "/docs/{**rest}", null),
            new RouteRegistration(typeof(PlainPage), "/plain", null),
        ]);

        var plan = RaskPrerender.PlanRoutes();

        Assert.Contains("/plain", plan.Paths);
        Assert.DoesNotContain("/products/{id}", plan.Paths);
        Assert.DoesNotContain("/docs/{**rest}", plan.Paths);

        Assert.Contains("/products/{id}", plan.Skipped);
        Assert.Contains("/docs/{**rest}", plan.Skipped);
    }

    [Fact]
    public async Task The_hosts_document_defaults_lead_the_head_with_the_script_before_the_stylesheets()
    {
        var defaults = new RaskDocumentDefaults(
            pathBase => pathBase + "/css/kit.css",
            "css/app.css");

        var html = (await RaskPrerender.RenderDocument(
            new TitledPage(), Services(defaults), TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken)).Html;

        Assert.Contains("<html lang=\"en\">", html, StringComparison.Ordinal);
        var order = new[] { "charset=\"utf-8\"", "name=\"viewport\"", "data-rask-appearance=\"\"", "/css/kit.css", "/css/app.css", "page</title>" }
            .Select(tag => html.IndexOf(tag, StringComparison.Ordinal))
            .ToArray();
        Assert.True(order[0] >= 0 && order.SequenceEqual(order.Order()), $"head out of order:\n{html}");
    }

    [Fact]
    public async Task An_App_that_writes_its_own_shell_keeps_its_own_html_element()
    {
        var defaults = new RaskDocumentDefaults(null, null);

        var html = (await RaskPrerender.RenderDocument(
            new OwnShellPage(), Services(defaults), TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken)).Html;

        Assert.Contains("<html lang=\"fr\">", html, StringComparison.Ordinal);
        Assert.Contains("data-rask-appearance=\"\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_with_no_defaults_writes_only_what_the_App_writes()
    {
        var html = (await RaskPrerender.RenderDocument(
            new PlainPage(), Services(), TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken)).Html;

        Assert.DoesNotContain("charset", html, StringComparison.Ordinal);
        Assert.Contains("<html lang=\"en\">", html, StringComparison.Ordinal);
    }

    private static IServiceProvider Services(RaskDocumentDefaults? defaults = null)
    {
        var services = new ServiceCollection();
        services.AddScoped<RouteState>();
        if (defaults is not null)
        {
            services.AddSingleton(defaults);
        }

        return services.BuildServiceProvider();
    }

    private sealed class TitledPage : Component
    {
        protected override Component? HeadAssets => Title["page"];

        protected override Component? Render() => Div["hello"];
    }

    private sealed class OwnShellPage : Component
    {
        protected override Component? Render() => Div["hello"];

        protected override Component Shell(Component head, Component body) => Html.Lang("fr")[head, Body[body]];
    }

    private sealed class PlainPage : Component
    {
        protected override Component? Render() => Div["hello"];
    }

    private sealed class AsyncPage : Component
    {
        private string? _value;

        protected override async Task OnMount()
        {
            await Task.Delay(20);
            _value = "loaded";
        }

        protected override Component? Render() => Div[_value ?? "loading"];
    }

    // A page with work for the browser: a redirect, an observer. With nobody there, asking throws.
    private sealed class BrowserPage(Task loads) : Component
    {
        private string _value = "loading";

        public int Painted { get; private set; }

        protected override async Task OnMount()
        {
            await loads;
            _value = "loaded";
        }

        protected override Task OnFirstRender()
        {
            Painted++;
            return Task.FromException(new InvalidOperationException("no browser"));
        }

        protected override Task OnRendered()
        {
            Painted++;
            return Task.CompletedTask;
        }

        protected override Component? Render() => Div[_value];
    }

    private sealed class ThrowingPage : Component
    {
        protected override Component? Render() => throw new InvalidOperationException("boom");
    }

    private sealed class NeverSettlesPage : Component
    {
        protected override Task OnMount() => new TaskCompletionSource().Task;

        protected override Component? Render() => Div["still-loading"];
    }

    private sealed class RouteEchoPage(RouteState route) : Component
    {
        protected override Component? Render() => Div[route.Path];
    }
}
