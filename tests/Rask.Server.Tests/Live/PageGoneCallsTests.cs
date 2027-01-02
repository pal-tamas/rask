using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Microsoft.JSInterop.Infrastructure;
using Rask.Core;
using Rask.Core.Diagnostics;
using Rask.Server.JSInterop;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.Live;

/// <summary>
///     A component that asks the browser for something as it leaves, and a reader who closes the page: nobody is there to
///     answer. The call ends at once, the session with it, and nothing is logged as a fault.
/// </summary>
public sealed class PageGoneCallsTests
{
    [Fact]
    public async Task A_call_made_as_the_page_leaves_ends_at_once_and_is_no_fault()
    {
        using var host = RaskTestHost.Create<TestApp>();
        var (page, session) = Opened(host, static (js, _) => js.InvokeVoidAsync("letGo").AsTask());
        var faults = new ConcurrentQueue<RaskDiagnosticEvent>();
        using var capture = RaskDiagnostics.Capture(faults.Enqueue);

        await RemovedAsync(host, session);

        Assert.IsType<JSDisconnectedException>(page.Ended);
        Assert.DoesNotContain(faults, static fault => fault.Category == "Rask.Lifecycle");
    }

    [Fact]
    public async Task A_call_already_on_its_way_ends_too()
    {
        using var host = RaskTestHost.Create<TestApp>();
        Task? asked = null;
        var (page, session) = Opened(host, (_, _) => asked!);
        asked = page.Js.InvokeVoidAsync("longWork").AsTask();
        var faults = new ConcurrentQueue<RaskDiagnosticEvent>();
        using var capture = RaskDiagnostics.Capture(faults.Enqueue);

        await RemovedAsync(host, session);

        Assert.IsType<JSException>(page.Ended);
        Assert.DoesNotContain(faults, static fault => fault.Category == "Rask.Lifecycle");
    }

    [Fact]
    public async Task A_hook_that_catches_it_runs_on_to_its_last_line()
    {
        using var host = RaskTestHost.Create<TestApp>();
        var saved = false;
        var (page, session) = Opened(host, async (js, _) =>
        {
            try
            {
                await js.InvokeVoidAsync("letGo");
            }
            catch (JSDisconnectedException)
            {
                // The page is gone, and what it held with it.
            }

            saved = true;
        });

        await RemovedAsync(host, session);

        Assert.True(saved);
        Assert.Null(page.Ended);
    }

    [Fact]
    public async Task A_hook_that_disposes_a_scripts_object_runs_on_to_its_last_line()
    {
        using var host = RaskTestHost.Create<TestApp>();
        IJSObjectReference? module = null;
        var letGo = false;
        var (page, session) = Opened(host, async (_, _) =>
        {
            await module!.DisposeAsync();
            letGo = true;
        });
        var imported = page.Js.InvokeAsync<IJSObjectReference>("import", "./chart.js");
        var asked = Assert.Single(session.JsInvokes.Drain() ?? []);
        DotNetDispatcher.EndInvokeJS(session.Services.GetRequiredService<RaskJSRuntime>(), $"[{asked.TaskId},true,{{\"__jsObjectId\":7}}]");
        module = await imported;

        await RemovedAsync(host, session);

        Assert.True(letGo); // the runtime itself takes a page that is gone as let go of
    }

    // The store waits for a removal already begun, so one that never ended kept the process from ending.
    [Fact]
    public async Task A_shutdown_that_meets_such_a_removal_ends()
    {
        var host = RaskTestHost.Create<TestApp>();
        var (page, session) = Opened(host, static (js, _) => js.InvokeVoidAsync("letGo").AsTask());
        host.Store.ScheduleRemoval(session.Id, TimeSpan.Zero);

        await Task.Run(host.Dispose, TestContext.Current.CancellationToken).WaitAsync(WaitFor.HangCeiling, TestContext.Current.CancellationToken);

        Assert.IsType<JSDisconnectedException>(page.Ended);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_handler_waiting_for_the_browser_as_the_reader_closes_the_page_is_no_fault(bool question)
    {
        var waiting = new Waiting { Question = question };
        using var host = RaskTestHost.Create<AskingApp>(services => services.AddSingleton(waiting));
        var html = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);
        var session = host.Store.Peek(MarkupAssert.SessionId(html))!;
        var connection = await LiveTestConnection.OpenAsync(host, LiveTransportKind.WebSocket, session.Id);
        var faults = new ConcurrentQueue<RaskDiagnosticEvent>();
        using var capture = RaskDiagnostics.Capture(faults.Enqueue);
        await connection.SendJsonAsync(new { id = Regex.Match(html, "data-rask-on-click=\"(h\\d+)\"").Groups[1].Value });
        await waiting.Asked.Task.WaitAsync(WaitFor.HangCeiling, TestContext.Current.CancellationToken);

        await connection.DisposeAsync();
        await host.Store.RemoveAsync(session.Id).WaitAsync(WaitFor.HangCeiling, TestContext.Current.CancellationToken);
        await waiting.Over.Task.WaitAsync(WaitFor.HangCeiling, TestContext.Current.CancellationToken);
        await session.LastHandlerTask.WaitAsync(WaitFor.HangCeiling, TestContext.Current.CancellationToken);

        Assert.DoesNotContain(faults, static fault => fault.Level is RaskLogLevel.Error or RaskLogLevel.Warning);
    }

    private static (AsksAsItLeaves Page, LiveSession Session) Opened(RaskTestHost host, Func<IJSRuntime, AsksAsItLeaves, Task> leave)
    {
        AsksAsItLeaves? page = null;
        var session = host.Store.Create(sp => page = new AsksAsItLeaves(sp.GetRequiredService<IJSRuntime>(), leave));
        _ = session.RenderInitialRoot(); // the first visit: a component that was never drawn leaves without its hook
        return (page!, session);
    }

    private static Task RemovedAsync(RaskTestHost host, LiveSession session) =>
        host.Store.RemoveAsync(session.Id).WaitAsync(WaitFor.HangCeiling, TestContext.Current.CancellationToken);

    private sealed class AsksAsItLeaves(IJSRuntime js, Func<IJSRuntime, AsksAsItLeaves, Task> leave) : Component
    {
        public IJSRuntime Js => js;

        public Exception? Ended { get; private set; }

        protected override string? HtmlLang => null;

        protected override async Task OnUnmount()
        {
            try
            {
                await leave(js, this);
            }
            catch (Exception ended)
            {
                Ended = ended;
                throw;
            }
        }

        protected override Component? Render() => Markup.H1["asks"];
    }

    private sealed class Waiting
    {
        public bool Question { get; init; }

        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Over { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class AskingApp(IJSRuntime js, Waiting waiting) : Component
    {
        protected override Component? Render() => Markup.Button.OnClick(Ask)["Ask"];

        private async Task Ask()
        {
            try
            {
                var answer = waiting.Question ? Confirm.Ask("Delete it?") : js.InvokeAsync<bool>("longWork").AsTask();
                waiting.Asked.SetResult();
                await answer;
            }
            finally
            {
                waiting.Over.SetResult();
            }
        }
    }
}
