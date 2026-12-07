using Rask.Core;
using Rask.Testing;

namespace Rask.UiTests.Components;

using static Rask.UiTests.Markup;

/// <summary>
///     <c>Ui.Form.Model(query)</c>: a working copy of what the query reads — skeleton rows while it loads, a re-read taken
///     in silently while nothing is changed, and kept, with a "changed meanwhile" and a reload, once something is.
/// </summary>
public sealed class UiQueryFormTests
{
    [Fact]
    public void While_the_query_reads_the_form_is_rows_of_skeleton()
    {
        var page = Page.Render(new NoteForm(new TaskCompletionSource<Note>().Task));

        var skeleton = page.FindAll("[data-ui-skeleton-line]").Count;

        Assert.True(skeleton > 0);
        Assert.False(page.Exists("#text"));
    }

    [Fact]
    public async Task A_re_read_is_taken_in_silently_while_the_reader_has_changed_nothing()
    {
        var form = new NoteForm(null) { Stored = "First" };
        var page = Page.Render(form);

        form.Stored = "Second";
        await page.On("#reread").Click();

        Assert.Equal("Second", page.Find("#text").Attribute("value"));
        Assert.DoesNotContain("Someone changed this meanwhile.", page.Render(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_re_read_keeps_what_the_reader_typed_and_says_so_until_they_reload()
    {
        var form = new NoteForm(null) { Stored = "First" };
        var page = Page.Render(form);
        await page.On("#text").Change("Mine");

        form.Stored = "Theirs";
        await page.On("#reread").Click();
        var (kept, said) = (page.Find("#text").Attribute("value"), page.Render());
        await page.Click("Reload");

        Assert.Equal("Mine", kept);
        Assert.Contains("Someone changed this meanwhile.", said, StringComparison.Ordinal);
        Assert.Equal("Theirs", page.Find("#text").Attribute("value"));
    }

    [Fact]
    public async Task A_submit_is_handed_the_working_copy()
    {
        var form = new NoteForm(null) { Stored = "First" };
        var page = Page.Render(form);

        await page.On("#text").Change("Mine");
        await page.On("form").Submit();

        Assert.Equal("Mine", form.Submitted?.Text);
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
            Ui.Form.Model(Read).OnSubmit(n =>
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
