using System.ComponentModel.DataAnnotations;
using Rask.Data;
using Rask.Values;

namespace Rask.Site.DataDemo;

/// <summary>One item of a note's checklist: a child of the <see cref="Note" />, saved with it.</summary>
public sealed class NoteItem : Entity<Guid>
{
    /// <summary>What a blank item is told, under its own row (<c>Items[1].Text</c>).</summary>
    public const string Missing = "An item says something.";

    /// <summary>What the item says: never blank, at most 200 characters.</summary>
    [MaxLength(200)]
#pragma warning disable S1144 // set by Note's generated Update through an [UnsafeAccessor], which Sonar does not see
    public string Text { get; private set; } = "";
#pragma warning restore S1144

    /// <summary>An item says something: a blank one is refused under its row, the note saved with none of the rows.</summary>
#pragma warning disable S1144 // found by convention: every save of the note asks it of each item
    protected override async IAsyncEnumerable<Problem> Saving()
    {
        if (string.IsNullOrWhiteSpace(Text))
        {
            yield return Problem.At(Text, Missing);
        }
    }
#pragma warning restore S1144
}
