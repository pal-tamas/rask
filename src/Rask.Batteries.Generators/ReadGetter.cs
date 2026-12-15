namespace Rask.Batteries.Generators;

/// <summary>
///     An expression-bodied getter of an entity a query can read — <c>public bool Counts =&gt; …</c> — as its read face
///     carries it and as Rask is handed its body (<see cref="QueriedGetterBody" />).
/// </summary>
/// <param name="Name">The getter's name: <c>Counts</c>.</param>
/// <param name="TypeName">Its type, in full, nullable as declared.</param>
/// <param name="Write">The body over the entity, as <see cref="QueriedGetterBody.Row" />'s.</param>
/// <param name="Read">The body over the read face, as <see cref="QueriedGetterBody.Row" />'s.</param>
/// <param name="ReadOwn">The body over the read face, as its own getter's.</param>
internal sealed record ReadGetter(string Name, string TypeName, string Write, string Read, string ReadOwn);
