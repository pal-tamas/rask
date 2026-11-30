namespace Rask.Cqrs;

/// <summary>
///     The stable name an event is stored under in the outbox — <c>[Event("supply.closed")]</c> — so renaming or moving
///     the type keeps the rows already waiting readable.
/// </summary>
/// <remarks>
///     <para>
///         Without it an event is stored under its full type name (<c>Supplies.SupplyClosed</c>), which is what every row
///         written before the attribute carries: give a renamed type its old full name here and those rows still run.
///     </para>
///     <para>
///         The names a project stores are listed in its <c>events.manifest</c>, one per line. An event deleted while its
///         name is still listed is RASK202: rows may still wait for it, so keep a no-op handler of an event with that name
///         until the outbox is empty, then delete the line (<c>docs/outbox.md#stable-event-names</c>).
///     </para>
/// </remarks>
/// <param name="name">The name stored rows carry; never change it once rows may carry it.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class EventAttribute(string name) : Attribute
{
    /// <summary>The name stored rows carry.</summary>
    public string Name { get; } = name;
}
