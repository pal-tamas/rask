using System.Net.WebSockets;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Server.Tests.Infrastructure;

#pragma warning disable RASK019 // test-infra app predates framework-managed <head>

namespace Rask.Server.Tests.WebSockets;

/// <summary>Where a test holds a save, and which names it saved.</summary>
public sealed class SaveGate
{
    public TaskCompletionSource Open { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<string> Saved { get; } = [];
}

/// <summary>Two forms side by side, whose saves both wait at the gate.</summary>
public sealed partial class TwoFormsApp(SaveGate gate) : Component
{
    private readonly Draft _first = new();
    private readonly Draft _second = new();

    protected override Component? Render() =>
    [
        Form.Model(_first).Id("first").OnSubmit(d => Save("first", d))[Input.Bind(() => _first.Name)],
        Form.Model(_second).Id("second").OnSubmit(d => Save("second", d))[Input.Bind(() => _second.Name)]
    ];

    private async Task Save(string form, Draft draft)
    {
        gate.Reached.TrySetResult();
        await gate.Open.Task;
        gate.Saved.Add(form + " " + draft.Name);
    }

    private sealed class Draft
    {
        public string Name { get; set; } = "";
    }
}

/// <summary>
///     A submit that comes for a form whose submit is still running: the browser holds the form and sends none, and the
///     host does not take its word for it — nothing runs, then or after, and the submit is answered.
/// </summary>
public sealed class LateSubmitTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_submit_that_comes_while_its_forms_runs_is_answered_and_never_saves()
    {
        await using var page = await OpenAsync();
        await page.Submit("first", 1);
        await page.Gate.Reached.Task.WaitAsync(Ct);

        await page.Submit("first", 2);
        await page.Submit("second", 3);
        await page.Queued(3);
        page.Gate.Open.SetResult();
        await page.Answered(3);

        Assert.Equal(["first ", "second "], page.Gate.Saved);
    }

    [Fact]
    public async Task The_next_submit_after_the_answer_saves_again()
    {
        await using var page = await OpenAsync();
        page.Gate.Open.SetResult();
        await page.Submit("first", 1);
        await page.Answered(1);

        await page.Submit("first", 2);
        await page.Answered(2);

        Assert.Equal(["first ", "first "], page.Gate.Saved);
    }

    // The value typed ahead of a late submit is the reader's all the same: only the save is dropped.
    [Fact]
    public async Task What_was_typed_ahead_of_a_late_submit_in_one_batch_is_kept_and_only_the_save_dropped()
    {
        await using var page = await OpenAsync();
        await page.Submit("first", 1);
        await page.Gate.Reached.Task.WaitAsync(Ct);

        await page.TypeAndSubmit("first", "typed", 2);
        await page.Submit("second", 4);
        await page.Queued(3);
        page.Gate.Open.SetResult();
        await page.Answered(4);
        await page.Submit("first", 5);
        await page.Answered(5);

        Assert.Equal(["first ", "second ", "first typed"], page.Gate.Saved);
    }

    [Fact]
    public async Task A_submit_sent_again_on_the_next_connection_saves_once_and_leaves_its_form_free()
    {
        await using var page = await OpenAsync();
        await page.Submit("first", 1);
        await page.Gate.Reached.Task.WaitAsync(Ct);

        await page.Reconnect();
        await page.Submit("first", 1);
        await page.Queued(2);
        page.Gate.Open.SetResult();
        await page.Answered(1);
        await page.Submit("first", 2);
        await page.Answered(2);

        Assert.Equal(["first ", "first "], page.Gate.Saved);
    }

    private static async Task<OpenPage> OpenAsync()
    {
        var host = RaskTestHost.Create<TwoFormsApp>(static services => services.AddSingleton<SaveGate>());
        var html = await host.Http.GetStringAsync("/", Ct);
        var page = new OpenPage(host, html);
        await page.Reconnect();
        return page;
    }

    private sealed class OpenPage(RaskTestHost host, string html) : IAsyncDisposable
    {
        private WebSocket? _socket;

        public SaveGate Gate { get; } = host.Services.GetRequiredService<SaveGate>();

        public async Task Reconnect()
        {
            _socket?.Abort();
            var session = MarkupAssert.SessionId(html);
            _socket = await host.WebSockets.ConnectAsync(host.WebSocketUri, Ct);
            await _socket.SendJsonAsync(new { type = "hello", session }, ct: Ct);
            await _socket.AttachedAsync(host, session);
        }

        public Task Submit(string form, long seq) => _socket!.SendJsonAsync(Frame(form, seq), ct: Ct);

        // The value and the submit behind it, as the browser sends them: one batch, numbered in order.
        public Task TypeAndSubmit(string form, string typed, long seq) => _socket!.SendJsonAsync(
            new
            {
                type = "batch",
                events = new object[] { new { id = Of(form, "data-rask-on-change"), type = "change", value = typed, seq }, Frame(form, seq + 1) },
            },
            ct: Ct);

        // Sent is not read: that many frames wait their turn or run, so the host has read each before the newest.
        public Task Queued(int frames)
        {
            var session = host.Store.Peek(MarkupAssert.SessionId(html))!;
            return WaitFor.True(() => session.PendingHandlers == frames, $"the host to have read {frames} frames");
        }

        public Task Answered(long seq) =>
            _socket!.ReceiveUntilAsync(frame => frame.Contains($"\"ack\",\"seq\":{seq}}}", StringComparison.Ordinal), $"the answer to event {seq}");

        public ValueTask DisposeAsync()
        {
            _socket?.Abort();
            _socket?.Dispose();
            host.Dispose();
            return ValueTask.CompletedTask;
        }

        private object Frame(string form, long seq) =>
            new { id = Of(form, "data-rask-on-submit"), type = "submit", form = new { }, seq };

        // The attribute as the form of that id draws it, on itself or on its field.
        private string Of(string form, string attribute) =>
            MarkupAssert.RequireAttr(html[html.IndexOf($"id=\"{form}\"", StringComparison.Ordinal)..], attribute);
    }
}
