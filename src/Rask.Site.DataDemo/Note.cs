using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;
using Rask.Values;

namespace Rask.Site.DataDemo;

/// <summary>
///     The one aggregate: a note with a title and a body. Its factory is <c>Note.Create(title, body)</c> — the
///     add form is <c>Form.For(Note.Create)</c> — and the generator writes <c>Note.Where(…)</c> to query it.
/// </summary>
public sealed class Note : Aggregate<Guid>, IHasTimestamps, IVersioned, IDeletable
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
    ///     An operation over the checklist: <c>Form.For(Note.Checklist, id)</c> is an editable list of its rows, a row
    ///     per item, and an item left blank is refused under its own row (<c>Items[1].Text</c>) as it is typed in — by
    ///     its <see cref="NoteItemText" />, which cannot be blank.
    /// </summary>
    public void Checklist(IReadOnlyList<NoteItemSpec> items) =>
        _ = Items.Sync(items, s => s.Id, NoteItem.For, static (item, spec) => item.Take(spec));

    /// <summary>
    ///     A new note: its generated entry <c>Note.Create(title, body)</c> saves it — the seed rows, and the add form,
    ///     <c>Form.For(Note.Create)</c>, which asks <see cref="NoteTitle" />'s rules as the title is left.
    /// </summary>
#pragma warning disable S1144 // reached by its generated entry Note.Create(…) through an [UnsafeAccessor], which Sonar does not see
    private static Note Create(NoteTitle title, string? body = null) =>
        new() { Id = Uuid.Create(), Title = title.Value, Body = string.IsNullOrWhiteSpace(body) ? null : body };
#pragma warning restore S1144

    /// <summary>
    ///     An operation: its generated entry <c>Note.Rename(id, version, title)</c> saves it, and
    ///     <c>Form.For(Note.Rename, id)</c> is a form over it, checked against <see cref="NoteTitle" />'s rules as it is typed in.
    /// </summary>
    public void Rename(NoteTitle title) => Title = title.Value;

    /// <summary>The welcome note stays: what its generated <c>Note.Delete(id, version)</c>, and the editor's Delete before it asks, refuse.</summary>
#pragma warning disable S1144 // found by convention: the generated domain rules reach it, as every delete asks it
    protected override async IAsyncEnumerable<Problem> DeletionRules()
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
