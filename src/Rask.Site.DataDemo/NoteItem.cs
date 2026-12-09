using System.ComponentModel.DataAnnotations;
using Rask.Data;

namespace Rask.Site.DataDemo;

/// <summary>One item of a note's checklist: a child of the <see cref="Note" />, saved with it.</summary>
public sealed class NoteItem : Entity<Guid>
{
    /// <summary>What the item says: never blank, at most 200 characters.</summary>
    [MaxLength(200)]
#pragma warning disable S1144 // set by Note's generated Update through an [UnsafeAccessor], which Sonar does not see
    public string Text { get; private set; } = "";
#pragma warning restore S1144
}
