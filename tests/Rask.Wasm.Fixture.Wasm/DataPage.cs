using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Data;
using Rask.Values;

namespace Rask.Wasm.Fixture.Wasm;

/// <summary>
///     The smallest Rask.Data use in a trimmed browser publish: an aggregate, a write through its generated
///     <c>Note.Create</c> and a read of it back, on a SQLite database in the tab's in-memory file system. What it proves
///     is that the trimmer leaves Rask.Data (and EF Core, rooted in the project file) whole enough to save and query.
/// </summary>
[Route("/data")]
public sealed partial class DataPage(NotesReady ready) : Component
{
    // Every note, by title: a save of a note reads it again.
    private Query<List<NoteRead>> Notes => Query(async () =>
    {
        await ready.Task.ConfigureAwait(false);
        return await Note.OrderBy(n => n.Title).Take(50).ConfigureAwait(false);
    });

    // Handed to its entry by the submit, and a new one in its place: the form starts empty again.
    private Note.CreateRequest _note = new();

    protected override Component? Render()
    {
        var notes = Notes;
        return Section[
            notes.State is Failed { Error: var failed } ? P.Id("data-error")[failed.ToString()] : null,
            P.Id("db-status")[$"db={ready.Task.Status} {ready.Task.Exception?.GetBaseException()}"],
            Ui.Form.Model(_note).OnSubmit(Add)[f => [
                Ui.Field.Bind(() => f.Title).Label("Title"),
                Ui.Button.Id("add-note").Type(Ui.ButtonType.Submit)["Add note"]
            ]],
            P.Id("note-count")[$"notes={notes.Data?.Count.ToString() ?? "loading"}"],
            Ul.Id("notes")[(notes.Data ?? []).Select(n => Li.Key(n.Id)[n.Title])],
            notes.Data is [{ } first, ..] ? NoteRetitle.Key(first.Id).NoteId(first.Id) : null
        ];
    }

    private async Task Add(Note.CreateRequest note)
    {
        await Note.Create(note).ConfigureAwait(true);
        _note = new();
    }
}

/// <summary>A stored note's title, changed: the edit's request read off the note and saved back, compared with what is stored.</summary>
public sealed partial class NoteRetitle : Component
{
    public required Guid NoteId { get; set; }

    private Query<Note.RetitleRequest> Model => Query(() => Note.RetitleRequest.Of(NoteId));

    protected override Component? Render() =>
        Ui.Form.Model(Model).OnSubmit(r => Note.Retitle(NoteId, r))[r => [
            Ui.Field[Ui.Label["New title"], Ui.Input.Bind(() => r.Title).Id("retitle"), Ui.Error],
            Ui.Button.Id("retitle-note").Submit["Retitle"]
        ]];
}

public sealed partial class Note : Aggregate<Guid>
{
    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }

    public string Title { get; private set; } = "";

    public static Task<Note> Create(NoteTitle title) => Create<Note>(() => new Note { Title = title.Value });

    public void Retitle(NoteTitle title) => Title = title.Value;

    public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Note> builder) =>
        builder.Property(n => n.Title).HasMaxLength(120);
}

/// <summary>A note's title: never blank, at most 120 characters. A blank one is refused in the note's own words.</summary>
public sealed partial record NoteTitle(string Value) : Text(Value, MaxLength: 120, Required: false)
{
    public const string Missing = "A note needs a title.";

    protected override IEnumerable<Problem> Rules()
    {
        if (Value.Length == 0)
        {
            yield return Problem.Whole(Missing);
        }
    }
}

public sealed class NotesDb(DbContextOptions<NotesDb> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // This browser app wires Rask.Data by hand, so it names its one aggregate (a Rask server app maps them all).
        modelBuilder.Entity<Note>();

        // Timestamps, the Version concurrency token and the aggregate's own key — always last.
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>Completes once the schema exists; a failure is kept, so the page can say what broke.</summary>
public sealed class NotesReady
{
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task Task => _ready.Task;

    internal void Set() => _ready.TrySetResult();

    internal void Fail(Exception error) => _ready.TrySetException(error);
}

/// <summary>Creates the table the first time the page asks.</summary>
public sealed class NotesDatabase(IDbContextFactory<NotesDb> contexts, NotesReady ready) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await using var dbScope = db.ConfigureAwait(false);
            await db.Database.EnsureCreatedAsync(cancellationToken).ConfigureAwait(false);
            ready.Set();
        }
        catch (Exception error)
        {
            ready.Fail(error);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
