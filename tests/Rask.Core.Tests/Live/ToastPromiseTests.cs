using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Diagnostics;
using Rask.Core.Live;
using Rask.Core.Messaging;
using Rask.Core.Routing;
using Rask.Wire;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Live;

using static Rask.Markup;

// One toast for work that takes a while (Toast.Promise), as a page has it: a press, the layout's outlet, the host's boundary.
[Collection("ConsoleRedirect")]
public partial class ToastPromiseTests
{
    private readonly TaskCompletionSource<string> _work = new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task One_toast_says_the_work_is_going_on_and_then_what_came_of_it()
    {
        var page = new Page(() => Toast.Promise(_work.Task, "Creating…", made => $"{made} created.", "Not created."));

        var press = page.Press();
        var meanwhile = page.Render();
        _work.SetResult("Event");
        await press;

        Assert.Equal(["Loading: Creating…"], Page.Toasts(meanwhile));
        Assert.Equal(["Success: Event created."], Page.Toasts(page.Render()));
    }

    [Fact]
    public async Task Work_that_fails_is_said_once_in_the_words_given_and_is_in_the_log()
    {
        var failure = new InvalidOperationException("Server=db.internal");
        var page = new Page(() => Toast.Promise(_work.Task, "Creating…", _ => "Created.", why => $"Not created: {why.GetType().Name}"));
        var lines = new List<RaskDiagnosticEvent>();

        using (RaskDiagnostics.Capture(lines.Add))
        {
            var press = page.Press();
            page.Render();
            _work.SetException(failure);
            await press;
        }

        Assert.Equal(["Error: Not created: InvalidOperationException"], Page.Toasts(page.Render()));
        Assert.Same(failure, Assert.Single(lines, static line => line.Level is RaskLogLevel.Error).Exception);
    }

    [Fact]
    public async Task A_refusal_says_its_own_sentence_and_nothing_else_is_said()
    {
        var page = new Page(() => Toast.Promise(_work.Task, "Closing…", _ => "Closed.", "Not closed."));

        var press = page.Press();
        page.Render();
        _work.SetException(new AlreadyClosed());
        await press;

        Assert.Equal(["Error: This was closed yesterday."], Page.Toasts(page.Render()));
    }

    [Fact]
    public async Task What_comes_after_work_that_failed_does_not_run()
    {
        var ran = false;
        var page = new Page(async () =>
        {
            await Toast.Promise((Task)_work.Task, "Creating…", "Created.", "Not created.");
            ran = true;
        });

        var press = page.Press();
        _work.SetException(new InvalidOperationException());
        await press;

        Assert.False(ran);
    }

    // The reader's own next event took them elsewhere: the work ends all the same, and the page they are on now says nothing of it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reader_who_leaves_loses_no_work_and_meets_no_toast_of_it_on_the_next_page(bool fails)
    {
        var made = "";
        var page = new Page(async () => made = await Toast.Promise(_work.Task, "Creating…", _ => "Created.", "Not created."));

        var press = page.Press();
        page.Render();
        page.Leave("/customers");
        var arrived = page.Render();
        if (fails)
        {
            _work.SetException(new InvalidOperationException());
        }
        else
        {
            _work.SetResult("Event");
        }

        await press;

        Assert.Empty(Page.Toasts(arrived));
        Assert.Empty(Page.Toasts(page.Render()));
        Assert.Equal(fails ? "" : "Event", made);
    }

    [Fact]
    public async Task Work_that_outlasts_many_toasts_still_says_how_it_ended()
    {
        var page = new Page(() => Toast.Promise(_work.Task, "Creating…", _ => "Created.", "Not created."));

        var press = page.Press();
        page.Say(Enumerable.Range(0, 100).Select(static n => $"news {n}"));
        page.Render();
        _work.SetResult("Event");
        await press;

        Assert.Equal("Success: Created.", Page.Toasts(page.Render())[0]);
    }

    [Fact]
    public async Task A_toast_taken_back_is_drawn_no_more()
    {
        ShowingToast said = default;
        var page = new Page(() =>
        {
            said = Toast.Info("Moved");
            return Task.CompletedTask;
        });

        await page.Press();
        var before = page.Render();
        said.Close();

        Assert.Equal(["Info: Moved"], Page.Toasts(before));
        Assert.Empty(Page.Toasts(page.Render()));
    }

    private sealed class AlreadyClosed : Conflict
    {
        public override string Sentence => "This was closed yesterday.";
    }

    private sealed class Page
    {
        private readonly RouteState _route = new() { Path = "/events" };
        private readonly Toaster _toaster = new();
        private readonly Navigator _navigator;
        private readonly RootErrorBoundary _root;
        private readonly ServiceProvider _services;

        internal Page(Func<Task> pressed)
        {
            _navigator = new Navigator(_route);
            _services = new ServiceCollection().AddSingleton<IToaster>(_toaster).AddSingleton(_route).AddSingleton(_navigator).BuildServiceProvider();
            _root = new RootErrorBoundary(new StubComponent(() => Div[
                Button.OnClick(pressed)["Go"],
                ToastOutlet.Template(static (messages, _) => Ul[messages.Select(static m => (Component)Li.Key(m.Id)[$"{m.Level}: {m.Message}"])])
            ]));
            Render();
        }

        internal string Render() => _root.RenderAsLiveRoot(_services);

        internal async Task Press()
        {
            using var payload = JsonDocument.Parse("{}");
            await _root.TryInvokeHandlerAsync(MarkupAssert.Attr(Render(), "data-rask-on-click")!, payload.RootElement, _services);
        }

        internal void Say(IEnumerable<string> news)
        {
            foreach (var one in news)
            {
                _toaster.Add(ToastLevel.Info, one);
            }
        }

        internal void Leave(string path)
        {
            _navigator.EventBegins();
            _route.Path = path;
        }

        internal static string[] Toasts(string html) => [.. System.Text.RegularExpressions.Regex.Matches(html, "<li[^>]*>([^<]*)</li>").Select(static m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value))];
    }
}
