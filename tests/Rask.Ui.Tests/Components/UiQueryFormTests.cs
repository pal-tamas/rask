using Rask.Core;
using Rask.Testing;
using Rask.Wire;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>
///     <c>Ui.Form.Model(query)</c> is Core's <c>Form.Model(query)</c> in the kit's look — what it does is tested there
///     (QueryFormTests): skeleton rows while the query reads, and a callout with a reload for the change made meanwhile.
/// </summary>
public sealed class UiQueryFormTests
{
    [Fact]
    public void While_the_query_reads_the_form_is_rows_of_skeleton()
    {
        var page = Rendered.Render(new NoteForm(new TaskCompletionSource<Note>().Task));

        var skeleton = page.FindAll("[data-ui-skeleton-line]").Count;

        Assert.True(skeleton > 0);
        Assert.False(page.Exists("#text"));
    }

    [Fact]
    public async Task The_change_made_meanwhile_is_a_callout_whose_button_reloads()
    {
        var form = new NoteForm(null) { Stored = "First" };
        var page = Rendered.Render(form);
        await page.On("#text").Change("Mine");

        form.Stored = "Theirs";
        await page.On("#reread").Click();
        var said = page.Render();
        var spaced = page.Find("[data-ui-callout]").Attribute("class");
        await page.Click("Reload");

        Assert.Contains("mb-6", spaced, StringComparison.Ordinal);
        Assert.Contains("Someone changed this meanwhile.", said, StringComparison.Ordinal);
        Assert.Equal("Theirs", page.Find("#text").Attribute("value"));
    }

    // TA, 2026-12-28: "Nincs ilyen company: <guid>." in a red callout. A record that is gone is no error, and its key is the log's.
    [Theory]
    [InlineData("en", "It is not there any more.")]
    [InlineData("hu", "Ez már nem létezik.")]
    public void A_record_that_is_gone_is_said_so_in_a_warning(string language, string sentence)
    {
        var gone = new RowMissing("No such company.") { Logged = "No such company: 7f3a." };

        var (said, html) = Failing(language, gone);

        Assert.Equal(sentence, said);
        Assert.Contains("role=\"alert\"", html, StringComparison.Ordinal);
        Assert.Contains("yellow", html, StringComparison.Ordinal);
        Assert.DoesNotContain("7f3a", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_refusal_of_the_apps_own_says_its_sentence()
    {
        var (said, _) = Failing("en", new Closed());

        Assert.Equal("This note is closed.", said);
    }

    [Theory]
    [InlineData("en", "The problem has been recorded.")]
    [InlineData("hu", "A hibát rögzítettük.")]
    public void What_went_wrong_is_said_to_be_recorded_and_never_in_the_exceptions_words(string language, string start)
    {
        var (said, html) = Failing(language, new KeyNotFoundException("Server=db1;Password=secret"));

        Assert.StartsWith(start, said, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", html, StringComparison.Ordinal);
    }

    // What the form shows a reader of `language` whose query ended in `thrown`.
    private static (string Said, string Html) Failing(string language, Exception thrown)
    {
        var said = "";
        var html = KitCulture.In(language, () =>
        {
            var page = Rendered.Render(new NoteForm(Task.FromException<Note>(thrown)));
            said = page.TextOf("[data-ui-callout]");
            return page.Html;
        });
        return (said, html);
    }

    [Theory]
    [InlineData("en", "Leave without saving?")]
    [InlineData("hu", "Elveti a módosításokat?")]
    public void It_asks_before_it_is_left_over_a_query_and_over_a_request_with_nothing_said(string language, string question)
    {
        var note = new Note();
        List<string?> asked = [];

        KitCulture.In(language, () =>
        {
            var over = Rendered.Render(new NoteForm(null));
            var held = Rendered.Render(() => Ui.Form.Model(note)[n => [Ui.Input.Bind(() => n.Text).Label("Text")]]);
            over.Render();
            held.Render();
            asked = [over.Find("form").Attribute("data-rask-confirm-leave"), held.Find("form").Attribute("data-rask-confirm-leave")];
            return "";
        });

        Assert.Equal([question, question], asked);
    }

    [Fact]
    public void Its_classes_are_the_forms_over_a_query_and_over_a_model()
    {
        var over = Rendered.Render(new NoteForm(null));
        var note = new Note();
        var held = Rendered.Render(() => Ui.Form.Model(note).Class("grid gap-4")[n => [Ui.Input.Bind(() => n.Text).Label("Text")]]);

        Assert.Contains("max-w-md", over.Find("form").Attribute("class"), StringComparison.Ordinal);
        Assert.Contains("grid gap-4", held.Find("form").Attribute("class"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task It_takes_the_steps_of_a_plain_form_over_a_query_and_over_a_model(bool overAQuery)
    {
        var form = new SteppedForm(overAQuery);
        var page = Rendered.Render(form);

        var drawn = page.Find("form");
        await page.On("form").Submit();

        Assert.Equal(["note", "grid gap-4", "max-width: 40rem", "note", "off", "Leave the note?"],
            [drawn.Attribute("id"), drawn.Attribute("class"), drawn.Attribute("style"), drawn.Attribute("data-kind"), drawn.Attribute("autocomplete"),
                drawn.Attribute("data-rask-confirm-leave")]);
        Assert.Equal((0, 1), (form.Submits, form.Refused));
    }

    private sealed class SteppedForm(bool overAQuery) : Component
    {
        private readonly Note _held = new();

        internal int Submits { get; private set; }

        internal int Refused { get; private set; }

        private Query<Note> Read => Query(() => Task.FromResult(new Note()));

        protected override Component? Render() =>
            (overAQuery ? Ui.Form.Model(Read) : Ui.Form.Model(_held))
                .Id("note").Class("grid", null, "gap-4").Style("max-width: 40rem").Data("kind", "note").Attributes("autocomplete", "off")
                .ConfirmLeave("Leave the note?")
                .OnSubmit(() =>
                {
                    Submits++;
                    return Task.CompletedTask;
                })
                .OnInvalidSubmit(_ =>
                {
                    Refused++;
                    return Task.CompletedTask;
                })[n => [Ui.Input.Bind(() => n.Text).Label("Text").Validate(static _ => ["Never."])]];
    }

    private sealed class Closed : Conflict
    {
        public override string Sentence => "This note is closed.";
    }

    private sealed class Note
    {
        public string? Text { get; set; }
    }

    private sealed class NoteForm(Task<Note>? pending) : Component
    {
        internal string Stored { get; set; } = "";

        internal Note? Submitted { get; private set; }

        private Query<Note> Read => Query(() => pending ?? Task.FromResult(new Note { Text = Stored }));

        protected override Component? Render() =>
        [
            Button.Id("reread").OnClick(() => Read.Reload())["Re-read"],
            Ui.Form.Model(Read).Class("max-w-md").OnSubmit(n =>
            {
                Submitted = n;
                return Task.CompletedTask;
            })[n => [
                Ui.Input.Bind(() => n.Text).Label("Text").Id("text"),
                Ui.Button.Submit["Save"]
            ]],
        ];
    }
}
