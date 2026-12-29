using Microsoft.JSInterop;
using Rask.Core;
using Rask.Server.Tests.Infrastructure;

#pragma warning disable RASK019 // test-infra apps predate framework-managed <head>

namespace Rask.Server.Tests.Endpoints;

// Mount is fire-and-forget: the walk starts it, keeps walking, and the continuation paints
// later over the live connection. Right once a socket exists, wrong for the first response — where
// "later" is after the bytes have gone. So a page that loads its data in Mount served its
// placeholder as the first paint and as the whole document every crawler saw.
public class QuiescentRenderTests
{
    [Fact]
    public async Task The_first_response_awaits_the_mount_hook_and_serves_the_data()
    {
        using var host = RaskTestHost.Create<AsyncDataApp>();

        var body = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Contains("forecast-loaded", body);
        Assert.DoesNotContain("still-loading", body);
    }

    [Fact]
    public async Task The_first_response_awaits_work_started_by_a_resolved_wave()
    {
        // The second wave exists because resolved data mounts new components, which start their own
        // work. A single wait would serve the parent's data and the child's placeholder.
        using var host = RaskTestHost.Create<NestedAsyncDataApp>();

        var body = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Contains("child-loaded", body);
        Assert.DoesNotContain("child-loading", body);
    }

    [Fact]
    public async Task The_first_response_awaits_a_nested_hook_whose_awaits_are_all_ConfigureAwait_false()
    {
        // The same wake-before-registration window as the test above, on the path where the hook's
        // continuation never reaches LifecycleSyncContext.Post at all (#1037).
        //
        // ConfigureAwait(false) is what library code is normally advised to write, so this is the
        // ORDINARY hook rather than an exotic one — and it takes the branch where the paint gate Post
        // registers does not exist. The tracked work used to complete strictly BEFORE the terminal
        // StateHasChanged that paints the resolved data, so the wave loop could wake in between,
        // re-render the stale child, find nothing pending and serve the placeholder at 200.
        using var host = RaskTestHost.Create<NestedConfigureAwaitApp>();

        var body = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Contains("ca-child-loaded", body);
        Assert.DoesNotContain("ca-child-loading", body);
    }

    [Fact]
    public async Task The_first_response_still_answers_within_budget_when_work_never_settles()
    {
        using var host = RaskTestHost.Create<NeverSettlesApp>(
            configureServer: o => o.QuiescenceTimeout = TimeSpan.FromMilliseconds(150));

        var started = DateTime.UtcNow;
        var response = await host.Http.GetAsync("/", TestContext.Current.CancellationToken);
        var elapsed = DateTime.UtcNow - started;

        response.EnsureSuccessStatusCode();
        // Served, not hung. The page keeps its live session and finishes loading over the socket
        // exactly as it does today.
        Assert.True(elapsed < TimeSpan.FromSeconds(5), $"took {elapsed}");
        Assert.Contains("still-loading", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_hook_awaiting_JavaScript_does_not_burn_the_budget()
    {
        // A JS call made during a render queues onto a frame, and during the GET there is no client
        // to send that frame to — so the awaiting task completes once the socket is up and never
        // before. Waiting for it buys nothing and costs the whole budget on EVERY page load. The
        // framework's own WASM auth sample restores its session exactly this way, which is how this
        // was found: every page of it took five seconds.
        using var host = RaskTestHost.Create<JsInteropOnMountApp>(
            configureServer: o => o.QuiescenceTimeout = TimeSpan.FromSeconds(5));

        var started = DateTime.UtcNow;
        var response = await host.Http.GetAsync("/", TestContext.Current.CancellationToken);
        var elapsed = DateTime.UtcNow - started;

        response.EnsureSuccessStatusCode();
        Assert.True(elapsed < TimeSpan.FromSeconds(2), $"took {elapsed}; the budget was spent waiting");
    }

    [Fact]
    public async Task With_the_timeout_disabled_the_first_response_keeps_the_synchronous_render()
    {
        using var host = RaskTestHost.Create<HeldDataApp>(
            configureServer: o => o.QuiescenceTimeout = TimeSpan.Zero);

        string body;
        try
        {
            body = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);
        }
        finally
        {
            HeldDataApp.Release.TrySetResult();
        }

        // Zero is the documented opt-out, and it must genuinely opt out — not merely wait less. The data is held
        // until the response is in: a delay of its own could land first on a loaded machine and prove nothing.
        Assert.Contains("still-loading", body);
    }
}

public sealed partial class HeldDataApp : Component
{
    internal static readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private string? _forecast;

    protected override Component? HeadAssets => Title["held-data"];

    protected override async Task OnMount()
    {
        await Release.Task;
        _forecast = "forecast-loaded";
    }

    protected override Component? Render() => Div[_forecast ?? "still-loading"];
}

public sealed partial class AsyncDataApp : Component
{
    private string? _forecast;

    protected override Component? HeadAssets => Title["async-data"];

    protected override async Task OnMount()
    {
        await Task.Delay(20);
        _forecast = "forecast-loaded";
    }

    protected override Component? Render() => Div[_forecast ?? "still-loading"];
}

public sealed partial class NestedAsyncDataApp : Component
{
    private bool _ready;

    protected override Component? HeadAssets => Title["nested-async-data"];

    protected override async Task OnMount()
    {
        await Task.Delay(20);
        _ready = true;
    }

    // The child only exists once the parent's data lands, so its own Mount cannot even
    // start until the second wave.
    protected override Component? Render() =>
        _ready ? Div[AsyncChild] : Div["parent-loading"];
}

public sealed partial class AsyncChild : Component
{
    private string? _value;

    protected override async Task OnMount()
    {
        await Task.Delay(20);
        _value = "child-loaded";
    }

    protected override Component? Render() => Span[_value ?? "child-loading"];
}

public sealed partial class NestedConfigureAwaitApp : Component
{
    private bool _ready;

    protected override Component? HeadAssets => Title["nested-configure-await"];

    // Every await here is ConfigureAwait(false), so nothing is ever posted back to the lifecycle sync
    // context and the terminal continuation is the only thing that can request the repaint.
    protected override async Task OnMount()
    {
        await Task.Delay(20).ConfigureAwait(false);
#pragma warning disable RASK384 // a hook that never comes back to the page is the case under test
        _ready = true;
#pragma warning restore RASK384
    }

    protected override Component? Render() =>
        _ready ? Div[ConfigureAwaitChild] : Div["parent-loading"];
}

public sealed partial class ConfigureAwaitChild : Component
{
    private string? _value;

    // The NESTED hook is what pins the fix: the root is force-dirtied every wave, so only a child
    // depends on its own StateHasChanged having run before the loop looks again.
    protected override async Task OnMount()
    {
        await Task.Delay(20).ConfigureAwait(false);
#pragma warning disable RASK384 // a hook that never comes back to the page is the case under test
        _value = "ca-child-loaded";
#pragma warning restore RASK384
    }

    protected override Component? Render() => Span[_value ?? "ca-child-loading"];
}

public sealed partial class NeverSettlesApp : Component
{
    private string? _value;

    protected override Component? HeadAssets => Title["never-settles"];

    protected override async Task OnMount()
    {
        await new TaskCompletionSource().Task;
        _value = "never";
    }

    protected override Component? Render() => Div[_value ?? "still-loading"];
}

public sealed partial class JsInteropOnMountApp(IJSRuntime js) : Component
{
    protected override Component? HeadAssets => Title["js-on-mount"];

    // Never completes during the GET: the call is queued for a frame that has no client yet.
    protected override async Task OnMount() =>
        await js.InvokeAsync<string>("sessionStorage.getItem", "token");

    protected override Component? Render() => Div["content"];
}
