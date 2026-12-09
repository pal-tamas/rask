using System.ComponentModel;

namespace Rask.Data;

/// <summary>
///     What <see cref="IDeletable" /> says underneath: an aggregate saying it has <c>x.Delete()</c>, the mark its next
///     <c>Save()</c> deletes it by. Say <see cref="IDeletable" />; this one alone generates nothing.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
#pragma warning disable CA1040 // a marker: the one constraint the generic x.Delete() asks
public interface IDeletes;
#pragma warning restore CA1040
