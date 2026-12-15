using Rask.Values;

namespace Rask.Data;

/// <summary>How Rask reads and writes the <c>ArchivedAt</c> an archivable entity declares, as its build registered it.</summary>
/// <param name="Get">Reads it.</param>
/// <param name="Set">Writes it, through its backing field (or a private setter).</param>
internal sealed record ArchivedAtAccess(Func<object, Timestamp?> Get, Action<object, Timestamp?> Set);
