using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     <c>b.StoredInUtc(f =&gt; f.FiledAt)</c> — a column of moments that already holds the UTC instant, in an app that keeps
///     its other moments as the wall clock (<see cref="StoredTimes.Local" />).
/// </summary>
public static class StoredInUtcBuilderExtensions
{
    /// <summary>
    ///     Keeps <paramref name="member" />'s column as the UTC instant it already holds — rows its code wrote from
    ///     <c>Clock.Now</c> — whatever the app chooses for its other moments, and never rewrites it.
    /// </summary>
    /// <typeparam name="TEntity">The entity that holds the moment.</typeparam>
    /// <typeparam name="TMoment">The moment's value object.</typeparam>
    /// <param name="entity">The entity's builder, in its <c>Configure</c>.</param>
    /// <param name="member">The moment: <c>f =&gt; f.FiledAt</c>.</param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     <para>
    ///         For an app with <c>AddRask(storedTimes: StoredTimes.Local)</c> whose table mixes the two: most columns kept
    ///         the wall clock, and one was always written as UTC (a filing's time, a queue's). That column is read and
    ///         written as the instant, and compared with a query's moment as one.
    ///     </para>
    ///     <para>
    ///         Under <see cref="StoredTimes.Utc" /> it tells the next migration the column holds UTC already: no step
    ///         rewrites it from the wall clock.
    ///     </para>
    /// </remarks>
    public static EntityTypeBuilder<TEntity> StoredInUtc<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity, TMoment>(
        this EntityTypeBuilder<TEntity> entity, Expression<Func<TEntity, TMoment?>> member)
        where TEntity : class
        where TMoment : Moment
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(member);

        entity.Property(member).Metadata.SetAnnotation(MomentsInUtc.StoredInUtc, true);
        return entity;
    }
}
