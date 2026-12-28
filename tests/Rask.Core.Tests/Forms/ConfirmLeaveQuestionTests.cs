using Rask.Core.Forms;
using Rask.Testing;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Forms;

using static Rask.Markup;

// TA, 2026-12-28: a form with `.ConfirmLeave()` and no words asked nothing on a live page, and what was typed was lost. The
// question is the framework's then, on every render, whatever the form is over.
public sealed class ConfirmLeaveQuestionTests
{
    private const string Question = "Leave without saving?";

    public static TheoryData<string> Forms => ["model", "query", "operation"];

    [Theory]
    [MemberData(nameof(Forms))]
    public async Task A_form_told_to_ask_with_no_words_asks_the_frameworks_question_on_every_render(string over)
    {
        var page = Rendered.Render(new NotePage(over, asks: true));
        await page.Settled();

        var first = page.Find("form").Attribute("data-rask-confirm-leave");
        page.Render();
        var again = page.Find("form").Attribute("data-rask-confirm-leave");

        Assert.Equal((Question, Question), (first, again));
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public async Task A_form_told_nothing_of_leaving_asks_nothing(string over)
    {
        var page = Rendered.Render(new NotePage(over, asks: false));
        await page.Settled();

        var asked = page.Find("form").Attribute("data-rask-confirm-leave");

        Assert.Null(asked);
    }

    private sealed class Note
    {
        public string? Text { get; set; }
    }

    private sealed class NotePage(string over, bool asks) : Component
    {
        private readonly Note _note = new();

        private Query<Note> Read => Query(() => Task.FromResult(new Note()));

        protected override Component? Render() => over switch
        {
            "model" => asks
                ? Form.Model(_note).OnSubmit(_ => { }).ConfirmLeave()[Input.Bind(() => _note.Text)]
                : Form.Model(_note).OnSubmit(_ => { })[Input.Bind(() => _note.Text)],
            "query" => (asks ? Form.Model(Read).ConfirmLeave() : Form.Model(Read))[n => [Input.Bind(() => n.Text)]],
            _ => (asks ? Operation().ConfirmLeave() : Operation())[n => [Input.Bind(() => n.Text)]],
        };

        private static OperationForm<Note> Operation() =>
            OperationForms.Of<Note>("note", static _ => Task.FromResult<Note?>(new Note()), static (_, _) => Task.CompletedTask, static () => true);
    }
}
