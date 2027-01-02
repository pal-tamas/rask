#pragma warning disable RASK014 // the test owns the roots it renders; there is no parent to build them

using Rask.Core.Forms;

namespace Rask.Core.Tests.Forms;

using static Rask.Markup;

/// <summary>
///     <c>Form.Model(query)</c>: a working copy of what the query reads — what the page gives while it loads, a re-read that
///     holds something else told with a reload and never taken, and the form's own save taken in silently.
/// </summary>
public sealed class QueryFormTests
{
    [Fact]
    public void While_the_query_reads_it_draws_what_the_page_gave_and_no_fields()
    {
        var page = Rendered.Render(new QueryNoteForm(new TaskCompletionSource<QueryNote>().Task) { Waiting = P.Id("waiting")["…"] });

        var (waiting, fields) = (page.Exists("#waiting"), page.Exists("#text"));

        Assert.True(waiting);
        Assert.False(fields);
    }

    [Fact]
    public void A_failed_read_draws_what_the_page_gave_for_it()
    {
        // A refusal is the answer at once; a passing fault would be tried again for seconds first.
        var page = Rendered.Render(new QueryNoteForm(Task.FromException<QueryNote>(new KeyNotFoundException("gone"))));

        Assert.Equal("gone", page.TextOf("#failed"));
        Assert.False(page.Exists("#text"));
    }

    // A form nobody gave words for a failure: it says what became of the record itself, and never the exception's own words.
    [Theory]
    [InlineData("gone", "It is not there any more.")]
    [InlineData("sentence", "There is no such note.")]
    [InlineData("down", "The problem has been recorded.")]
    public void A_record_that_cannot_be_read_is_said_where_the_app_says_nothing(string how, string told)
    {
        Exception thrown = how switch { "gone" => new RowMissing("note 7f3a90"), "sentence" => new NoNote(), _ => new KeyNotFoundException("the key 7f3a90") };

        var page = Rendered.Render(new UnsaidNoteForm(thrown));

        Assert.Contains(told, page.TextOf("[role=\"alert\"]"), StringComparison.Ordinal);
        Assert.False(page.Exists("#waiting"));
        Assert.DoesNotContain("7f3a90", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void What_an_app_says_of_a_failure_wins_over_the_forms_own_words()
    {
        var page = Rendered.Render(() => Context.Provide(new QueryFormLook { Failed = static _ => P.Id("app")["The app's words."] })[new UnsaidNoteForm(new NoNote())]);
        Assert.Equal("The app's words.", page.TextOf("#app"));
        Assert.False(page.Exists("[role=\"alert\"]"));
    }

    [Fact]
    public async Task A_re_read_that_holds_something_else_is_told_and_never_taken_even_while_the_server_knows_of_no_change()
    {
        // What the reader is typing is the browser's alone until their next action.
        var form = new QueryNoteForm(null) { Stored = "First" };
        var page = Rendered.Render(form);

        form.Stored = "Second";
        await page.On("#reread").Click();
        var (kept, said) = (page.Find("#text").Attribute("value"), page.Render());
        await page.Click("Reload");

        Assert.Equal("First", kept);
        Assert.Contains("Someone changed this meanwhile.", said, StringComparison.Ordinal);
        Assert.Equal("Second", page.Find("#text").Attribute("value"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_re_read_that_holds_the_same_draws_nothing(bool typed)
    {
        var form = new QueryNoteForm(null) { Stored = "First" };
        var page = Rendered.Render(form);
        if (typed)
        {
            await page.On("#text").Change("Mine");
        }

        await page.On("#reread").Click();

        Assert.Equal(typed ? "Mine" : "First", page.Find("#text").Attribute("value"));
        Assert.DoesNotContain("Someone changed this meanwhile.", page.Render(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_apps_look_is_drawn_wherever_the_form_says_none_of_its_own()
    {
        var look = new QueryFormLook
        {
            Loading = () => P.Id("app-waiting")["…"],
            Failed = _ => P.Id("app-failed")["No."],
            ChangedMeanwhile = reload => P.Id("app-meanwhile")[Button.Id("app-take").Type(ButtonType.Button).OnClick(() => reload())["Theirs"]],
        };
        var pending = new QueryNoteForm(new TaskCompletionSource<QueryNote>().Task);
        var own = new QueryNoteForm(new TaskCompletionSource<QueryNote>().Task) { Waiting = P.Id("waiting")["…"] };
        var form = new QueryNoteForm(null) { Stored = "First" };
        var changing = Rendered.Render(Context.Provide(look)[form]);

        form.Stored = "Second";
        await changing.On("#reread").Click();
        var told = changing.Exists("#app-meanwhile");
        await changing.On("#app-take").Click();

        Assert.True(Rendered.Render(Context.Provide(look)[pending]).Exists("#app-waiting"));
        Assert.False(Rendered.Render(Context.Provide(look)[own]).Exists("#app-waiting"));
        Assert.True(told);
        Assert.Equal("Second", changing.Find("#text").Attribute("value"));
    }

    [Fact]
    public async Task Its_content_is_told_while_the_submit_runs()
    {
        var saved = new TaskCompletionSource();
        var page = Rendered.Render(new QueryNoteForm(null) { Stored = "First", Submits = _ => saved.Task });

        var submit = page.On("form").Submit();
        page.Render();
        var during = page.TextOf("form button");
        saved.SetResult();
        await submit;

        Assert.Equal("Saving", during);
        Assert.Equal("Save", page.TextOf("form button"));
    }

    [Fact]
    public async Task A_row_added_to_a_list_of_the_model_is_something_else()
    {
        var form = new QueryNoteForm(null) { Stored = "First" };
        var page = Rendered.Render(form);

        form.Tags = ["new"];
        await page.On("#reread").Click();

        Assert.Contains("Someone changed this meanwhile.", page.Render(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_re_read_keeps_what_the_reader_typed_and_says_so_until_they_reload()
    {
        var form = new QueryNoteForm(null) { Stored = "First" };
        var page = Rendered.Render(form);
        await page.On("#text").Change("Mine");

        form.Stored = "Theirs";
        await page.On("#reread").Click();
        var (kept, said) = (page.Find("#text").Attribute("value"), page.Render());
        await page.Click("Reload");

        Assert.Equal("Mine", kept);
        Assert.Contains("Someone changed this meanwhile.", said, StringComparison.Ordinal);
        Assert.Equal("Theirs", page.Find("#text").Attribute("value"));
        Assert.DoesNotContain("Someone changed this meanwhile.", page.Render(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_page_can_say_the_change_made_meanwhile_its_own_way()
    {
        var form = new QueryNoteForm(null) { Stored = "First", Own = true };
        var page = Rendered.Render(form);
        await page.On("#text").Change("Mine");

        form.Stored = "Theirs";
        await page.On("#reread").Click();
        var said = page.TextOf("#meanwhile");
        await page.On("#take").Click();

        Assert.Equal("Changed. Take theirs", said);
        Assert.Equal("Theirs", page.Find("#text").Attribute("value"));
    }

    [Fact]
    public async Task A_submit_is_handed_the_working_copy()
    {
        var form = new QueryNoteForm(null) { Stored = "First" };
        var page = Rendered.Render(form);

        await page.On("#text").Change("Mine");
        await page.On("form").Submit();

        Assert.Equal("Mine", form.Submitted?.Text);
    }

    [Fact]
    public async Task What_the_form_saved_itself_is_taken_in_silently_when_the_query_reads_it_again()
    {
        var form = new QueryNoteForm(null) { Stored = "First" };
        var page = Rendered.Render(form);
        await page.On("#text").Change("Mine");
        await page.On("form").Submit();

        form.Stored = "Mine, as stored";
        await page.On("#reread").Click();

        Assert.Equal("Mine, as stored", page.Find("#text").Attribute("value"));
        Assert.DoesNotContain("Someone changed this meanwhile.", page.Render(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_is_typed_after_the_save_is_kept_when_the_query_reads_again()
    {
        var form = new QueryNoteForm(null) { Stored = "First" };
        var page = Rendered.Render(form);
        await page.On("#text").Change("Mine");
        await page.On("form").Submit();
        await page.On("#text").Change("Mine, again");

        form.Stored = "Theirs";
        await page.On("#reread").Click();

        Assert.Equal("Mine, again", page.Find("#text").Attribute("value"));
        Assert.Contains("Someone changed this meanwhile.", page.Render(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_submit_keeps_what_was_typed_when_the_query_reads_again()
    {
        var form = new QueryNoteForm(null) { Stored = "First", Submits = _ => throw new Stale("Changed.") };
        var page = Rendered.Render(form);
        await page.On("#text").Change("Mine");
        await page.On("form").Submit();

        form.Stored = "Theirs";
        await page.On("#reread").Click();

        Assert.Equal("Mine", page.Find("#text").Attribute("value"));
        Assert.Contains("Someone changed this meanwhile.", page.Render(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_re_read_that_lands_while_the_submit_still_runs_is_neither_told_nor_taken_until_it_ends()
    {
        var saving = new TaskCompletionSource();
        var form = new QueryNoteForm(null) { Stored = "First", Submits = _ => saving.Task };
        var page = Rendered.Render(form);
        await page.On("#text").Change("Mine");
        var submit = page.On("form").Submit();

        form.Stored = "Mine, as stored";
        await form.ReadAgain();
        var during = page.Render();
        saving.SetResult();
        await submit;

        Assert.Contains("Mine\"", during, StringComparison.Ordinal);
        Assert.DoesNotContain("Someone changed this meanwhile.", during, StringComparison.Ordinal);
        Assert.Contains("Mine, as stored", page.Render(), StringComparison.Ordinal);
    }
}

internal sealed class QueryNote
{
    public string? Text { get; set; }

    public List<QueryNoteTag> Tags { get; init; } = [];
}

internal sealed class NoNote : NotFound
{
    public override string Sentence => "There is no such note.";
}

internal sealed partial class UnsaidNoteForm(Exception thrown) : Component
{
    private Query<QueryNote> Read => Query(() => Task.FromException<QueryNote>(thrown));

    protected override Component? Render() => Form.Model(Read).Loading(P.Id("waiting")["Loading"])[n => [Input.Bind(() => n.Text)]];
}

internal sealed record QueryNoteTag(string Name);

internal sealed partial class QueryNoteForm(Task<QueryNote>? pending) : Component
{
    internal string Stored { get; set; } = "";

    internal string[] Tags { get; set; } = [];

    internal Component? Waiting { get; init; }

    internal bool Own { get; init; }

    internal Func<QueryNote, Task>? Submits { get; init; }

    internal QueryNote? Submitted { get; private set; }

    internal Task ReadAgain() => Read.Reload();

    private Query<QueryNote> Read => Query(() => pending ?? Task.FromResult(new QueryNote { Text = Stored, Tags = [.. Tags.Select(static t => new QueryNoteTag(t))] }));

    protected override Component? Render()
    {
        var form = Form.Model(Read)
            .Loading(Waiting)
            .Failed(e => P.Id("failed")[e.Message])
            .OnSubmit(n =>
            {
                Submitted = n;
                return Submits?.Invoke(n) ?? Task.CompletedTask;
            });
        return
        [
            Button.Id("reread").OnClick(() => Read.Reload())["Re-read"],
            (Own ? form.ChangedMeanwhile(reload => P.Id("meanwhile")["Changed. ", Button.Id("take").Type(ButtonType.Button).OnClick(() => reload())["Take theirs"]]) : form)[(n, submit) => [
                Input.Bind(() => n.Text).Id("text"),
                Button.Type(ButtonType.Submit)[submit.Submitting ? "Saving" : "Save"]
            ]],
        ];
    }
}
