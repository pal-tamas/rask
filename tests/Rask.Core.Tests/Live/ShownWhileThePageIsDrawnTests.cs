#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;
using Rask.Core.Querying;
using Rask.Values;
using Rask.Wire;

namespace Rask.Core.Tests.Live;

using static Rask.Markup;

/// <summary>
///     A handler that has run past its budget is repainted while it still runs (<c>Component.InvokeWithRenderingAsync</c>), so
///     its write can ask what the page showed (<see cref="ShownVersions" />) while another thread walks the page. The walk
///     refills every component's child map: read beside it, the map was either changed under the reader ("Collection was
///     modified": Eszaf, 2026-12-28, an uploaded file stored and never put on its invoice) or half full, and a dialog that
///     was not in it yet left the write to be checked against the newer row of the list behind it.
/// </summary>
public sealed partial class ShownWhileThePageIsDrawnTests
{
    private static readonly QuerySite ReadsCrates = new([typeof(Crate)], null);

    [Fact]
    public void A_handler_asking_while_the_page_is_drawn_is_answered_by_the_dialog_it_stands_in()
    {
        var page = new Page();
        using var session = new DrawnSession(page);
        session.Drawn("dialog 4");
        page.List.SavedAt(5);
        var ask = AskButton().Match(session.Drawn("list 5")).Groups[1].Value;
        var asking = new Thread(() => page.TryInvokeHandlerAsync(ask, JsonDocument.Parse("{}").RootElement).GetAwaiter().GetResult());

        // The handler runs already when its repaint begins, and asks with the page half drawn: the list in it and the
        // dialog not yet, until the handler has its answer or waits for the page.
        page.Between.DrawnWith(() =>
        {
            page.HalfDrawn.Set();
            SpinWait.SpinUntil(() => page.Asks && asking.ThreadState is (ThreadState.Stopped or ThreadState.WaitSleepJoin));
        });
        asking.Start();
        page.Running.Wait(TestContext.Current.CancellationToken);
        session.Draw();
        asking.Join();

        Assert.Equal((new RowVersion(4), new RowVersion(4)), (page.Answer, page.DeleteAnswer));
    }

    // A host tears the page down on a thread of its own, under a handler that is not done.
    [Fact]
    public void A_handler_asking_while_the_page_is_torn_down_is_answered_by_the_dialog_it_stands_in()
    {
        var page = new Page();
        using var session = new DrawnSession(page);
        session.Drawn("dialog 4");
        page.List.SavedAt(5);
        var ask = AskButton().Match(session.Drawn("list 5")).Groups[1].Value;
        var asking = new Thread(() => page.TryInvokeHandlerAsync(ask, JsonDocument.Parse("{}").RootElement).GetAwaiter().GetResult());

        // Half torn down: the list is gone and the dialog is still to go, until the handler has its answer.
        page.Between.UnmountedWith(() =>
        {
            page.HalfDrawn.Set();
            SpinWait.SpinUntil(() => page.Asks && asking.ThreadState is (ThreadState.Stopped or ThreadState.WaitSleepJoin));
        });
        asking.Start();
        page.Running.Wait(TestContext.Current.CancellationToken);
        session.DisposeTree();
        asking.Join();

        Assert.Equal((new RowVersion(4), new RowVersion(4)), (page.Answer, page.DeleteAnswer));
    }

    // TA, 2026-12-23: a published event was lost to the same "Collection was modified", asked between two of a batch.
    [Fact]
    public void A_listener_asked_about_while_the_page_is_drawn_is_found_on_it()
    {
        var page = new Page();
        using var session = new DrawnSession(page);
        session.Drawn("dialog 4");
        var asks = false;
        var stays = false;
        var asking = new Thread(() =>
        {
            Volatile.Write(ref asks, true);
            stays = session.ListenerStaysThroughRender(page.Dialog);
        });

        page.Between.DrawnWith(() =>
        {
            asking.Start();
            SpinWait.SpinUntil(() => Volatile.Read(ref asks) && asking.ThreadState is (ThreadState.Stopped or ThreadState.WaitSleepJoin));
        });
        session.Draw();
        asking.Join();

        Assert.True(stays);
    }

    [GeneratedRegex("data-rask-on-click=\"([^\"]+)\"")]
    private static partial Regex AskButton();

    private sealed class Crate;

    private sealed record CrateRead(int Id, RowVersion Version);

    /// <summary>A list of crates, something slow to draw, and a dialog opened over the list: each shows crate 2 as it read it.</summary>
    private sealed partial class Page : Component
    {
        private bool _asks;

        public Page()
        {
            List = new Showing("list", null);
            Dialog = new Showing("dialog", new Asker(this));
        }

        public Showing List { get; }

        public Showing Dialog { get; }

        public Slow Between { get; } = new();

        public ManualResetEventSlim Running { get; } = new();

        public ManualResetEventSlim HalfDrawn { get; } = new();

        public RowVersion? Answer { get; private set; }

        public RowVersion? DeleteAnswer { get; private set; }

        public bool Asks => Volatile.Read(ref _asks);

        // As a write does that has run past its handler's budget.
        public void Ask()
        {
            Running.Set();
            HalfDrawn.Wait();
            Volatile.Write(ref _asks, true);
            Answer = PageVersions.Page!.Shown(typeof(Crate), typeof(CrateRead), 2);
            DeleteAnswer = PageVersions.Page!.ShownToDelete(typeof(Crate), typeof(CrateRead), 2, held: null)?.Version;
        }

        protected override Component? Render() => Div[List, Between, Dialog];
    }

    private sealed partial class Showing(string label, Component? inside) : Component
    {
        private int _version = 4;

        private Query<List<CrateRead>> Rows => Query(ReadsCrates, _ => Task.FromResult<List<CrateRead>>([new CrateRead(2, new RowVersion(_version))]));

        // As a colleague's save is read by the list behind an open dialog.
        public void SavedAt(int version)
        {
            _version = version;
            _ = Rows.Reload();
        }

        protected override Component? Render() => Div[P[Rows.Data is { } rows ? $"{label} {rows[0].Version.Value}" : "loading"], inside];
    }

    private sealed partial class Asker(Page page) : Component
    {
        protected override Component? Render() => Button.OnClick(() => page.Ask())["Ask"];
    }

    private sealed partial class Slow : Component
    {
        private Action? _whileDrawn;
        private Action? _whileUnmounted;

        public void DrawnWith(Action work) => _whileDrawn = work;

        public void UnmountedWith(Action work) => _whileUnmounted = work;

        protected override bool BypassRenderCache => true;

        protected override Task OnUnmount()
        {
            _whileUnmounted?.Invoke();
            return Task.CompletedTask;
        }

        protected override Component? Render()
        {
            _whileDrawn?.Invoke();
            return null;
        }
    }

    /// <summary>A live session drawn by the test, with no browser at its other end.</summary>
    private sealed class DrawnSession(Component page)
        : LiveSessionBase(page, new ServiceCollection().BuildServiceProvider(), LiveDiffMode.DisabledFull)
    {
        public string Draw() => RenderTreeToHtml(publishOnly: false, out _).ToString();

        public string Drawn(string text)
        {
            var html = string.Empty;
            Assert.True(SpinWait.SpinUntil(() => (html = Draw()).Contains(text, StringComparison.Ordinal), TimeSpan.FromSeconds(30)), html);
            return html;
        }

        protected override Task RequestRenderInternalAsync(bool publishOnly) => Task.CompletedTask;

        protected override Task RenderInScopeCoreAsync() => Task.CompletedTask;

        protected override ValueTask SendFrameAsync(ReadOnlyMemory<byte> frame) => default;

        protected override void Dispose(bool disposing)
        {
        }
    }
}
