/*
<page title="Building with an AI assistant" group="Start here" order="2"
      description="Point an AI coding assistant at llms.txt and show it one complete feature, so that it writes a .NET app the way Rask is written today."
      search="Building .NET apps with an AI coding assistant" files="Note NotesPage NoteTests" />

An assistant writes good Rask code when it has read how Rask is written today. Give it one address:

| Address | What it reads there |
|---|---|
| `https://rask.sh/llms.txt` | every page with a line on each: the place to start |
| `https://rask.sh/llms-full.txt` | all pages in one file |
| `https://rask.sh/docs/guides/forms.md` | one page as Markdown: the address of the page, with `.md` |

In the instructions of your repository, `AGENTS.md` or whatever your tool reads:

```text
This app is written with Rask. Read https://rask.sh/llms.txt before you write code, and the page of the subject you work on.
Run `dotnet build` and `dotnet test` after every change. A RASK error names the page that explains it.
```

## What a feature looks like

One folder with three things: the aggregate, its page and its tests. This one is complete.
*/

using Shop.Features.Shared;

namespace Shop.Features.Notes;

public sealed partial record NoteText(string Value) : Multiline(Value, MaxLength: 500);

public sealed partial class Note : Aggregate<NoteId>
{
    public Moment CreatedAt { get; }

    public NoteText Text { get; private set; }

    public BelongsTo<User>? Author { get; private set; }

    public static Task<Note> Create(NoteText text) =>
        Create<Note>(() => new Note { Text = text, Author = User.Current?.Id });

    public new void Delete() => base.Delete();
}
