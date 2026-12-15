namespace Rask.Data;

/// <summary>
///     One of Rask's own plumbing tables — a login session, a queue, a cache — whose rows a transaction writes beside its
///     aggregate without making it a second one: never counted against <see cref="RaskDataOptions.OneAggregatePerTransaction" />,
///     and given no entries.
/// </summary>
/// <remarks>
///     Internal: Rask knows its own tables (outbox, jobs, mail, sessions, passkeys, stored files, cache, push subscribers).
///     An app's table that is truly plumbing is not an aggregate, so it needs no marker (RASK365).
/// </remarks>
#pragma warning disable CA1040 // a marker: the interface IS the declaration, read by the generator
internal interface IInfrastructure;
#pragma warning restore CA1040
