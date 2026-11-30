namespace Rask.Cqrs;

/// <summary>
///     Runs a <c>static Task On(E e, …)</c> in memory, right after the save that raised <c>E</c> commits, instead of
///     through the outbox: <c>[Immediate] static Task On(OrderPlaced e, IPriceCache cache) =&gt; cache.Forget(e.Id);</c>.
/// </summary>
/// <remarks>
///     For what can be rebuilt — a cache, a counter, a screen. It is lost if the process stops between the commit and the
///     handler, and it is not retried; anything that must happen stays durable, the default.
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class ImmediateAttribute : Attribute;
