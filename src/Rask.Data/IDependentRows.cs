using System.Diagnostics.CodeAnalysis;

namespace Rask.Data;

/// <summary>The rows of <typeparamref name="TDependent" /> that name a parent: what a bound <c>HasMany</c> of them queries.</summary>
/// <typeparam name="TDependent">The dependent aggregate.</typeparam>
internal interface IDependentRows<[DynamicallyAccessedMembers(DataTrimming.Entity)] TDependent>
    where TDependent : class
{
    /// <summary>The dependents of <paramref name="owner" />, as a query that has not run yet; none for one never saved.</summary>
    ModelQuery<TDependent> Of(object owner);
}
