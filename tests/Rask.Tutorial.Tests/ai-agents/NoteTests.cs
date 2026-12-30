using Shop.Features.Notes;

namespace Shop.Tests.Features.Notes;

public sealed class NoteTests
{
    [Fact]
    public async Task A_note_is_stored()
    {
        await using var database = await TestDatabase.Start();

        await Note.Create(NoteText.Create("Buy tea"));

        Assert.Equal(1, await Note.Count());
    }

    [Fact]
    public async Task A_note_without_text_is_refused_on_the_form()
    {
        await using var database = await TestDatabase.Start();

        await Test.FormShows<Note.CreateRequest>(m => m.Text, "", "This field is required.");
    }
}

/*
## What it gets wrong

| It writes | Rask's way |
|---|---|
| a service that saves, or a `DbContext` in a page | a method of the aggregate, called by its name: `Note.Create(…)` |
| the same rule in the page and in the class | the rule in the value object or the aggregate; the form asks it |
| `new NoteText("…")` | `NoteText.Create("…")` |
| a registration in `Program.cs` for its own class | nothing: a class a page asks for is found |
| settings in code | [`appsettings.json`](https://rask.sh/docs/guides/configuration/), under `Rask` |
| `try` and `catch` around a save, to show the message | nothing: a [refusal](https://rask.sh/docs/guides/refusals/) shows itself |

## The common mistake

Letting it write from memory. What it remembers of Rask may be old; the page it is told to read is not.
*/
