using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Messaging;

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

    // Toasts stack, and a stack is read at a glance: three show, and a fourth sends the oldest away.
    [Fact]
    public void Three_toasts_show_at_once_and_a_fourth_sends_the_oldest_away()
    {
        IToaster toast = new Toaster();
        var (host, sp) = Build(toast);
        host.RenderAsLiveRoot(sp);
        toast.Info("first");
        toast.Info("second");
        toast.Info("third");
        var three = host.RenderAsLiveRoot(sp);

        toast.Info("fourth");
        var four = host.RenderAsLiveRoot(sp);

        Assert.Contains("first", three);
        Assert.Contains("third", three);
        Assert.DoesNotContain("first", four);
        Assert.Contains("second", four);
        Assert.Contains("fourth", four);
    }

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
