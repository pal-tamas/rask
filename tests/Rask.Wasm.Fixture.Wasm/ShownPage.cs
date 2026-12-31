using Rask.Core;
using Rask.Core.Routing;
using Rask.Data;

namespace Rask.Wasm.Fixture.Wasm;

using Ui = Rask.Old.Ui;

/// <summary>
///     A browser page checks what it showed, as a server page does: it loads a note by hand into a field of its own, the
///     note is changed elsewhere, and the page's version-less <c>Note.Retitle(id, …)</c> is refused with Rask's sentence —
///     the field kept — until the reader's Reload in the toast loads it again.
/// </summary>
[Route("/shown")]
public sealed partial class ShownPage(NotesReady ready, Elsewhere elsewhere) : Component
{
    private Guid _id;
    private string _title = "loading";
    private string _elsewhere = "";

    // Loaded by hand, so a change elsewhere never writes over it; the note is made the first time only — the toast's
    // Reload runs this again.
    protected override async Task OnMount()
    {
        await ready.Task.ConfigureAwait(true);
        if (_id == Guid.Empty)
        {
            _id = (await Note.Create(NoteTitle.Create("first")).ConfigureAwait(true)).Id;
        }

        _title = (await Note.Find(_id).ConfigureAwait(true)).Title;
    }

    protected override Component? Render() => Div[
        P.Id("shown-title")[_title],
        P.Id("elsewhere-done")[_elsewhere],
        Button.Id("elsewhere").OnClick(ChangeElsewhere)["Change it elsewhere"],
        Button.Id("save").OnClick(Save)["Save"],
        Ui.Toast
    ];

    private async Task ChangeElsewhere()
    {
        await elsewhere.Retitle(_id, "elsewhere").ConfigureAwait(true);
        _elsewhere = "changed elsewhere";
    }

    private async Task Save()
    {
        await Note.Retitle(_id, NoteTitle.Create(_title + "!")).ConfigureAwait(true);
        _title = (await Note.Find(_id).ConfigureAwait(true)).Title;
    }
}

/// <summary>
///     Changes a note on no page — as a job or another tab would: the flow it runs in carries none of the page's, so it is
///     checked from its own load to its own save and the page is told nothing of it.
/// </summary>
public sealed class Elsewhere(IServiceProvider services)
{
    public Task Retitle(Guid id, string title)
    {
        using (ExecutionContext.SuppressFlow())
        {
            return Task.Run(async () =>
            {
                using (Db.UseScope(services))
                {
                    await Note.Retitle(id, NoteTitle.Create(title)).ConfigureAwait(false);
                }
            });
        }
    }
}
