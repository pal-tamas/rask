using Rask.Core;
using Rask.Testing;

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
