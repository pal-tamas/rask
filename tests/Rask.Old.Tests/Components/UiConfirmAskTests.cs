using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using Rask.TestSupport;

namespace Rask.OldTests.Components;

/// <summary>
///     <c>await Ui.Confirm.Ask("…")</c>: a question from code, handed to the page's runtime with the words and the tone
///     the chain set, and its answer handed back.
/// </summary>
/// <remarks>
///     What the browser does with it — the dialog opening, Yes, No, Escape, focus — is <c>ConfirmAskTests</c> in
///     <c>Rask.Server.E2E.Tests</c> and <c>ConfirmWasmTests</c> in <c>Rask.Site.E2E.Tests</c>. These hold the call
///     the runtime is made, and what each of its outcomes becomes.
/// </remarks>
public sealed partial class UiConfirmAskTests : Rask.Testing.ComponentTest
{
    [Fact]
    public async Task Ask_hands_the_runtime_the_question_and_leaves_the_words_to_the_layouts_dialog()
    {
        var js = new AnsweringJs(true);
        using var work = Ambient.Enter(Services(js));

        var yes = await Ui.Confirm.Ask("Save it anyway?");

        Assert.True(yes);
        Assert.Equal("__raskConfirm.ask", js.Identifier);
        Assert.Equal(["Save it anyway?", null, null, null, null], js.Arguments);
    }

    [Fact]
    public async Task The_words_and_the_tone_set_on_the_chain_are_the_questions_own()
    {
        var js = new AnsweringJs(false);
        using var work = Ambient.Enter(Services(js));

        var yes = await Ui.Confirm.Heading("Km").No("Nem").Yes("Igen").Primary().Ask("Rögzíti a km-t?");

        Assert.False(yes);
        Assert.Equal(["Rögzíti a km-t?", "Km", "Nem", "Igen", "primary"], js.Arguments);
    }

    [Fact]
    public async Task Primary_false_asks_in_the_danger_tone_whatever_the_layout_drew()
    {
        var js = new AnsweringJs(true);
        using var work = Ambient.Enter(Services(js));

        await Ui.Confirm.Primary(false).Ask("Delete it?");

        Assert.Equal("danger", js.Arguments![4]);
    }

    [Fact]
    public async Task A_page_with_no_Ui_Confirm_is_told_what_to_place()
    {
        var js = new AnsweringJs(null);
        using var work = Ambient.Enter(Services(js));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Ui.Confirm.Ask("Save it anyway?"));

        Assert.Contains("found no Ui.Confirm on the page", error.Message, StringComparison.Ordinal);
        Assert.Contains("Place Ui.Confirm once in the layout", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Work_cancelled_while_it_is_asked_is_answered_no()
    {
        var js = new AnsweringJs(true) { Cancels = true };
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        using var work = Ambient.Enter(Services(js));
        using var token = Ambient.Enter(cancelled.Token);

        var yes = await Ui.Confirm.Ask("Save it anyway?");

        Assert.False(yes);
        Assert.Equal(cancelled.Token, js.Token);
    }

    [Fact]
    public async Task A_page_that_went_away_is_answered_no()
    {
        var js = new AnsweringJs(true) { Disconnects = true };
        using var work = Ambient.Enter(Services(js));

        var yes = await Ui.Confirm.Ask("Save it anyway?");

        Assert.False(yes);
    }

    [Fact]
    public async Task Asked_outside_any_work_it_says_where_to_ask_from()
    {
        using var nothing = Ambient.Enter((IServiceProvider?)null);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Ui.Confirm.Ask("Save it anyway?"));

        Assert.Contains("outside an event handler or a lifecycle hook", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_question_is_refused()
    {
        var js = new AnsweringJs(true);
        using var work = Ambient.Enter(Services(js));

        await Assert.ThrowsAsync<ArgumentException>(() => Ui.Confirm.Ask(" "));

        Assert.Null(js.Identifier);
    }

    [Fact]
    public async Task Require_asks_the_same_question_in_the_same_words_and_goes_on_with_yes()
    {
        var js = new AnsweringJs(true);
        using var work = Ambient.Enter(Services(js));

        await Ui.Confirm.Heading("Km").No("Nem").Yes("Igen").Primary().Require("Rögzíti a km-t?");

        Assert.Equal("__raskConfirm.ask", js.Identifier);
        Assert.Equal(["Rögzíti a km-t?", "Km", "Nem", "Igen", "primary"], js.Arguments);
    }

    // No, Escape, the close button and a press outside are one answer: false.
    [Fact]
    public async Task Require_calls_the_work_off_on_any_answer_but_yes()
    {
        using var work = Ambient.Enter(Services(new AnsweringJs(false)));

        await Assert.ThrowsAsync<OperationCanceledException>(() => Ui.Confirm.Require("Save it anyway?"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Require_left_unanswered_is_never_yes(bool cancelled)
    {
        using var work = Ambient.Enter(Services(new AnsweringJs(true) { Cancels = cancelled, Disconnects = !cancelled }));

        await Assert.ThrowsAsync<OperationCanceledException>(() => Ui.Confirm.Require("Save it anyway?"));
    }

    [Fact]
    public async Task Require_where_nobody_can_be_asked_throws_and_names_itself()
    {
        using var nothing = Ambient.Enter((IServiceProvider?)null);
        var nowhere = await Assert.ThrowsAsync<InvalidOperationException>(() => Ui.Confirm.Require("Save it anyway?"));
        using var page = Ambient.Enter(Services(new AnsweringJs(null)));
        var noDialog = await Assert.ThrowsAsync<InvalidOperationException>(() => Ui.Confirm.Require("Save it anyway?"));

        Assert.Contains("Ui.Confirm.Require was called outside", nowhere.Message, StringComparison.Ordinal);
        Assert.Contains("Ui.Confirm.Require found no Ui.Confirm", noDialog.Message, StringComparison.Ordinal);
    }

    // A page written at build time has no reader: whether a question reaches a runtime that never answers, as the browser
    // host's does there, or finds none at all, the work behind it does not go on.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_page_rendered_with_no_reader_does_not_go_on_behind_a_required_question(bool runtime)
    {
        var services = new ServiceCollection().AddScoped<Rask.Core.Routing.RouteState>();
        if (runtime)
        {
            services.AddSingleton<IJSRuntime>(new SilentJs());
        }

        await using var provider = services.BuildServiceProvider();
        var page = await Rask.Core.Live.RaskPrerender.RenderDocument(
            new StubComponent(() => ConfirmingPage), provider, TimeSpan.FromMilliseconds(200),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.DoesNotContain("went on", page.Html, StringComparison.Ordinal);
        Assert.Equal(runtime, page.TimedOut);
        Assert.Equal(!runtime, page.Faulted);
    }

    private static ServiceProvider Services(IJSRuntime js) =>
        new ServiceCollection().AddSingleton(js).BuildServiceProvider();

    // Takes the call and never answers it.
    private sealed class SilentJs : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            new(new TaskCompletionSource<TValue>().Task.WaitAsync(cancellationToken));
    }

    // The runtime's side of the call: records it, and answers as the page would.
    private sealed class AnsweringJs(bool? answer) : IJSRuntime
    {
        public bool Cancels { get; init; }

        public bool Disconnects { get; init; }

        public string? Identifier { get; private set; }

        public object?[]? Arguments { get; private set; }

        public CancellationToken Token { get; private set; }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) =>
            InvokeAsync<TValue>(identifier, CancellationToken.None, args);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
        {
            Identifier = identifier;
            Arguments = args;
            Token = cancellationToken;
            if (Cancels)
            {
                throw new TaskCanceledException();
            }

            if (Disconnects)
            {
                throw new JSDisconnectedException("gone");
            }

            return ValueTask.FromResult((TValue)(object?)answer!);
        }
    }
}

/// <summary>A page that asks as it is mounted, and says whether it went on.</summary>
internal sealed partial class ConfirmingPage : Rask.Core.Component
{
    private string _said = "waits";

    protected override async Task OnMount()
    {
        await Ui.Confirm.Require("Save it anyway?");
        _said = "went on";
    }

    protected override Rask.Core.Component? Render() => P[_said];
}
