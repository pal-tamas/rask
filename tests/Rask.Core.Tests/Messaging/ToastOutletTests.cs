using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Rask.Core.Messaging;
using Rask.Core.Routing;

#pragma warning disable RASK014 // test harness instantiates StubComponent directly

namespace Rask.Core.Tests.Messaging;

using static Rask.Markup;

// ToastOutlet is the headless display half: it drains the scoped IToaster into its own list (on mount and
// on Changed) and hands the messages to a caller-owned Template with a dismiss callback. These pin the
// drain-on-mount path, the drain-on-Changed path, the consumed-once contract, dismissal, and the opt-in
// AutoDismissAfter timer.
public partial class ToastOutletTests
{
    // The Template renders each message's text and captures the dismiss callback so a test can drive it.
    private static Func<Component> Outlet(out Func<Action<int>?> dismiss)
    {
        Action<int>? captured = null;
        dismiss = () => captured;
        return () => ToastOutlet
            .Template((msgs, d) =>
        {
            captured = d;
            return Div[msgs.Select(m => (Component)Span.Key(m.Id.ToString())[m.Message])];
        });
    }

    private static (StubComponent Host, IServiceProvider Sp) Build(IToaster toast)
    {
        var sp = new ServiceCollection().AddSingleton(toast).BuildServiceProvider();
        return (new StubComponent(Outlet(out _)), sp);
    }

    [Fact]
    public void A_message_queued_before_mount_shows_on_the_first_render()
    {
        IToaster toast = new Toaster();
        toast.Success("Saved"); // queued before the outlet exists — the redirect-then-show case
        var (host, sp) = Build(toast);

        var html = host.RenderAsLiveRoot(sp);

        Assert.Contains("Saved", html);
    }

    [Fact]
    public void A_message_added_after_mount_shows_on_the_rerender()
    {
        IToaster toast = new Toaster();
        var host = new StubComponent(Outlet(out _));
        var sp = new ServiceCollection().AddSingleton<IToaster>(toast).BuildServiceProvider();

        var first = host.RenderAsLiveRoot(sp); // mounts + subscribes; nothing queued yet

        Assert.DoesNotContain("Later", first);

        toast.Info("Later");                   // fires Changed → outlet drains
        var second = host.RenderAsLiveRoot(sp);

        Assert.Contains("Later", second);
    }

    // How many show is the template's to say (Flux's group keeps every toast raised): the outlet sends none away.
    [Fact]
    public void Every_toast_raised_stays_until_it_is_dismissed()
    {
        IToaster toast = new Toaster();
        var (host, sp) = Build(toast);
        host.RenderAsLiveRoot(sp);

        foreach (var word in new[] { "first", "second", "third", "fourth", "fifth" })
        {
            toast.Info(word);
        }

        var html = host.RenderAsLiveRoot(sp);

        Assert.Contains("first", html);
        Assert.Contains("fifth", html);
    }

    // Flux's <flux:toast> goes with the page on `wire:navigate`; @persist('toast') keeps it. The kit's outlets forget the
    // toasts showing when the path changes, and a raw outlet (mounted once in the layout) keeps them.
    [Fact]
    public void An_outlet_that_forgets_on_navigation_drops_the_toasts_showing_and_shows_the_one_the_navigation_raised()
    {
        IToaster toast = new Toaster();
        var route = new RouteState { Path = "/orders" };
        var sp = new ServiceCollection().AddSingleton(toast).AddSingleton(route).BuildServiceProvider();
        var outlet = new ToastOutlet { Template = Words, KeepsAcrossNavigation = false };
        var host = new StubComponent(() => outlet);
        toast.Info("before");
        var shown = host.RenderAsLiveRoot(sp);

        route.Query = new QueryCollection(new Dictionary<string, StringValues>(StringComparer.Ordinal) { ["page"] = "2" });
        var paged = host.RenderAsLiveRoot(sp);
        toast.Info("raised by the navigation");
        route.Path = "/orders/42";
        var navigated = host.RenderAsLiveRoot(sp);

        Assert.Contains("before", shown);
        Assert.Contains("before", paged);
        Assert.DoesNotContain("before", navigated);
        Assert.Contains("raised by the navigation", navigated);
    }

    // Go() in the handler that raised it, or in the page it opened: the toast tells of that event, wherever it sends the
    // reader, and whether or not a repaint drew it meanwhile. The next link they follow takes it away.
    [Fact]
    public void A_toast_drawn_before_its_own_event_sends_the_reader_on_goes_with_them_and_leaves_with_the_next_event()
    {
        IToaster toast = new Toaster();
        var route = new RouteState { Path = "/orders" };
        var navigator = new Navigator(route);
        var sp = new ServiceCollection().AddSingleton(toast).AddSingleton(route).AddSingleton(navigator).BuildServiceProvider();
        var outlet = new ToastOutlet { Template = Words, KeepsAcrossNavigation = false };
        var host = new StubComponent(() => outlet);
        host.RenderAsLiveRoot(sp);
        toast.Info("from before");

        string sentOn;
        using (navigator.EnterHandler())
        {
            toast.Info("saved");
            Assert.Contains("saved", host.RenderAsLiveRoot(sp));
            navigator.NavigateTo("/orders/42");
            sentOn = host.RenderAsLiveRoot(sp);
        }

        using (navigator.EnterHandler(goesOn: true))
        {
            navigator.NavigateTo("/orders/42/lines");
        }

        var handedOn = host.RenderAsLiveRoot(sp);
        navigator.EventBegins();
        route.Path = "/customers";
        var left = host.RenderAsLiveRoot(sp);

        Assert.DoesNotContain("from before", sentOn);
        Assert.Contains("saved", sentOn);
        Assert.Contains("saved", handedOn);
        Assert.DoesNotContain("saved", left);
    }

    [Fact]
    public void A_raw_outlet_keeps_its_toasts_across_a_navigation()
    {
        IToaster toast = new Toaster();
        var route = new RouteState { Path = "/orders" };
        var sp = new ServiceCollection().AddSingleton(toast).AddSingleton(route).BuildServiceProvider();
        var host = new StubComponent(() => ToastOutlet.Template(Words));
        toast.Info("kept");
        host.RenderAsLiveRoot(sp);

        route.Path = "/orders/42";

        Assert.Contains("kept", host.RenderAsLiveRoot(sp));
    }

    private static Component Words(IReadOnlyList<ToastMessage> messages, Action<int> dismiss) =>
        Div[messages.Select(m => (Component)Span.Key(m.Id.ToString())[m.Message])];

    [Fact]
    public void The_outlet_consumes_once_leaving_the_service_empty()
    {
        IToaster toast = new Toaster();
        toast.Info("once");
        var (host, sp) = Build(toast);

        host.RenderAsLiveRoot(sp); // outlet drains the queue into itself

        // The service no longer holds the message — a second outlet (or Consume) sees nothing.
        Assert.Empty(toast.Consume());
    }

    [Fact]
    public void With_no_messages_the_outlet_renders_nothing()
    {
        IToaster toast = new Toaster();
        var (host, sp) = Build(toast);

        var html = host.RenderAsLiveRoot(sp);

        Assert.DoesNotContain("<span", html);
    }

    [Fact]
    public void Dismissing_a_message_removes_it()
    {
        IToaster toast = new Toaster();
        toast.Warning("bye");
        var host = new StubComponent(Outlet(out var dismiss));
        var sp = new ServiceCollection().AddSingleton<IToaster>(toast).BuildServiceProvider();

        Assert.Contains("bye", host.RenderAsLiveRoot(sp));

        dismiss()!.Invoke(0); // dismiss the message with Id 0 (first queued)
        var after = host.RenderAsLiveRoot(sp);

        Assert.DoesNotContain("bye", after);
    }

    [Fact]
    public async Task AutoDismissAfter_removes_the_message_once_the_delay_elapses()
    {
        IToaster toast = new Toaster();
        toast.Info("gone soon");
        var host = new StubComponent(() => ToastOutlet
            .Template((msgs, _) =>
                Div[msgs.Select(m => (Component)Span.Key(m.Id.ToString())[m.Message])])
            .AutoDismissAfter(TimeSpan.FromMilliseconds(80)));
        var sp = new ServiceCollection().AddSingleton<IToaster>(toast).BuildServiceProvider();

        // Shows on first render and schedules the one-shot 80 ms timer.
        Assert.Contains("gone soon", host.RenderAsLiveRoot(sp));

        // The timer fires on a thread-pool thread and removes the message; poll a re-render until it clears.
        var html = string.Empty;
        await WaitFor.True(
            () => !(html = host.RenderAsLiveRoot(sp)).Contains("gone soon", StringComparison.Ordinal),
            "the toast's timer to take its message down");

        Assert.DoesNotContain("gone soon", html);
    }

    [Fact]
    public async Task An_outlet_whose_template_times_its_toasts_starts_no_timer_of_its_own()
    {
        IToaster toast = new Toaster();
        toast.Info("still here");
        var outlet = new ToastOutlet
        {
            Template = (msgs, _) => Div[msgs.Select(m => (Component)Span.Key(m.Id.ToString())[m.Message])],
            AutoDismissAfter = TimeSpan.FromMilliseconds(40),
            TemplateTimes = true,
        };
        var host = new StubComponent(() => outlet);
        var sp = new ServiceCollection().AddSingleton<IToaster>(toast).BuildServiceProvider();
        host.RenderAsLiveRoot(sp);

        await Task.Delay(200, TestContext.Current.CancellationToken);

        Assert.Contains("still here", host.RenderAsLiveRoot(sp));
    }
}
