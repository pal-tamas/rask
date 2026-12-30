using System.Diagnostics.CodeAnalysis;

namespace Rask.Data;

/// <summary>
///     A <see cref="BelongsToMany{TTarget}" /> that may not be empty: a tank's pistols. A save that leaves it empty is refused under it,
///     and an entry's list of its name is required, as any required field is.
/// </summary>
/// <typeparam name="TTarget">The aggregate, or the part of another aggregate, referred to.</typeparam>
#pragma warning disable CA1710 // the name an aggregate reads as, beside BelongsTo and HasMany
public sealed class BelongsToOneOrMany<[DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget> : BelongsToMany<TTarget>, IOneOrMany
#pragma warning restore CA1710
    where TTarget : class, IEntity;
