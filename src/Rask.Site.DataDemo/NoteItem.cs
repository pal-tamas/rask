using Rask.Data;

namespace Rask.Site.DataDemo;

/// <summary>One item of a note's checklist: a child of the <see cref="Note" />, saved with it.</summary>
public sealed class NoteItem : Entity<Guid>
{
    /// <summary>What the item says: never blank (<see cref="NoteItemText" />).</summary>
    public NoteItemText Text { get; private set; } = null!;
}
