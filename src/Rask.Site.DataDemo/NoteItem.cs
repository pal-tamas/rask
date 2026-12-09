using Rask.Data;

namespace Rask.Site.DataDemo;

/// <summary>One item of a note's checklist: a child of the <see cref="Note" />, saved with it.</summary>
public sealed class NoteItem : Entity<Guid>
{
    /// <summary>What the item says: never blank (<see cref="NoteItemText" />).</summary>
#pragma warning disable S1144 // set by Note's generated Update through an [UnsafeAccessor], which Sonar does not see
    public NoteItemText Text { get; private set; }
#pragma warning restore S1144
}
