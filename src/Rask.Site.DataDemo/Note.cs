using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;
using Rask.Values;

namespace Rask.Site.DataDemo;

/// <summary>
///     The one aggregate: a note with a title, a body and a checklist. Its create opener is <c>Note.Create(title, body)</c>
///     — the add form is <c>Form.For(Note.Create)</c> — its update opener maps the generated <c>UpdateRequest</c>, the
///     checklist's rows among what it takes, and the generator writes <c>Note.Where(…)</c> to query it.
/// </summary>
public sealed partial class Note : Aggregate<Guid>, IHasTimestamps, IVersioned
{
    /// <summary>What the list shows first, and what a search ranks highest.</summary>
    [MaxLength(120)]
    public string Title { get; private set; } = "";

    /// <summary>The text a search snippet is cut from.</summary>
    [MaxLength(2000)]
    public string? Body { get; private set; }

    /// <summary>The note's checklist, in the order its form lists the items (<see cref="Configure" />).</summary>
    public HasMany<NoteItem> Items { get; } = [];

    /// <summary>The checklist keeps its order: each item's place is stored, and they load back in it.</summary>
    /// <param name="note">The note's builder.</param>
    public static void Configure(EntityTypeBuilder<Note> note) => note.InOrder(n => n.Items);

    /// <summary>
    ///     A new note, saved: the opener is the entry <c>Note.Create(title, body)</c> — the seed rows, and the add form,
    ///     <c>Form.For(Note.Create)</c>, which asks <see cref="NoteTitle" />'s rules as the title is left.
    /// </summary>
    /// <param name="title">The note's title.</param>
    /// <param name="body">Its text, or nothing.</param>
    /// <returns>The saved note.</returns>
    public static Task<Note> Create(NoteTitle title, string? body = null) =>
        Create<Note>(() => new Note { Title = title.Value, Body = string.IsNullOrWhiteSpace(body) ? null : body });

    /// <summary>
    ///     The edit: <c>Note.Update(id, version, request)</c> writes the title, the body and the checklist — a row with an id
    ///     onto its item, one without added, an item no row names removed.
    /// </summary>
    /// <param name="r">The note as the form says it should be.</param>
    public void Update(UpdateRequest r) => base.Update(r);

    /// <summary>Deletes the note: <c>Note.Delete(id, version)</c> and the editor's Delete, its <see cref="Deleting" /> asked first.</summary>
    public new void Delete() => base.Delete();

    /// <summary>
    ///     An operation: its generated entry <c>Note.Rename(id, version, title)</c> saves it, and
    ///     <c>Form.For(Note.Rename, id)</c> is a form over it, checked against <see cref="NoteTitle" />'s rules as it is typed in.
    /// </summary>
    public void Rename(NoteTitle title) => Title = title.Value;

    /// <summary>The welcome note stays: what its generated <c>Note.Delete(id, version)</c>, and the editor's Delete before it asks, refuse.</summary>
#pragma warning disable S1144 // found by convention: the generated domain rules reach it, as every delete asks it
    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        if (string.Equals(Title, Welcome, StringComparison.Ordinal))
        {
            yield return Problem.Whole("The welcome note stays.");
        }
    }
#pragma warning restore S1144

    /// <summary>The seeded note the demo keeps.</summary>
    internal const string Welcome = "Welcome to Rask";
}
