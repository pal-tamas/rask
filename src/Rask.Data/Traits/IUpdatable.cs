namespace Rask.Data;

/// <summary>
///     The aggregate's own public <c>Update(…)</c> gets a generated <c>X.Update(id, version, …)</c> — the edit a form makes
///     — as <see cref="IDeletable" /> gets it <c>X.Delete(id)</c>. Without it there is no <c>X.Update</c> entry.
/// </summary>
#pragma warning disable CA1040 // a marker: the interface IS the declaration, read by the generator
public interface IUpdatable;
#pragma warning restore CA1040
