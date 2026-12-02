using System.ComponentModel;

namespace Rask.Data;

/// <summary>
///     What <see cref="IDeletable" /> and <see cref="ISoftDeletes" /> share: an aggregate saying either one has
///     <c>x.Delete()</c>, the mark its next <c>Save()</c> deletes it by. Say one of those two; this one alone generates
///     nothing.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
#pragma warning disable CA1040 // a marker: the one constraint the generic x.Delete() asks, so a type saying both is not ambiguous
public interface IDeletes;
#pragma warning restore CA1040
