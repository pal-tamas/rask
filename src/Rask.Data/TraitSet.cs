using System.ComponentModel;

namespace Rask.Data;

/// <summary>
///     The traits an entity has, as the generator read them: the stamps it declares, the <c>Version</c> every aggregate has,
///     and what its interfaces say. Written by generated code only.
/// </summary>
[Flags]
[EditorBrowsable(EditorBrowsableState.Never)]
public enum TraitSet
{
    /// <summary>Nothing: no framework column, no generated delete.</summary>
    None = 0,

    /// <summary>A declared <c>CreatedAt</c>, stamped when the row is added.</summary>
    Created = 1,

    /// <summary>A declared <c>UpdatedAt</c>, stamped on every save that changes the row.</summary>
    Updated = 2,

    /// <summary>The <c>Version</c> concurrency token every aggregate has.</summary>
    Versioned = 4,

    // 8 and 16 were IHasCreateForm and IHasUpdateForm, 64 and 512 ISoftDeletes (archiving replaced it), 256 IBroadcasts:
    // retired, and not given out again. 1024 is the archive's (ConventionRegistry.Archivable), which no marker says.

    /// <summary>A public <c>Delete()</c> — <c>public new void Delete() =&gt; base.Delete();</c>: it may be deleted.</summary>
    Deletable = 32,

    /// <summary><see cref="Rask.Data.IBelongsTo{TTenant}" />, named on the root or reached through it.</summary>
    PerTenant = 128,
}
