using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     <c>b.Property(d =&gt; d.RecordedAt).StoredInUtc()</c> — a column of moments whose values ARRIVE as UTC from outside
///     the app, in an app that keeps its moments as the wall clock (<see cref="StoredTimes.Local" />).
/// </summary>
public static class StoredInUtcBuilderExtensions
{
    /// <summary>
    ///     Keeps the column as the UTC instant its values arrive as — a tachograph's card download, whose activity times
    ///     are UTC by regulation — whatever the app chooses for its other moments, and never rewrites it.
    /// </summary>
    /// <typeparam name="TMoment">The moment's value object.</typeparam>
    /// <param name="property">The moment's builder: <c>b.Property(d =&gt; d.RecordedAt)</c>.</param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     <para>
    ///         Only for values that really come in as UTC from an external source. Everything the app makes itself — a
    ///         moment from <c>Clock.Now</c>, one a person typed, a wall time read off a file — is stored as the app's other
    ///         moments are; RASK167 flags a moment of the app's own clock written into a column marked here.
    ///     </para>
    ///     <para>
    ///         The column is read and written as the instant, compared with a query's moment as one, and its <c>.Day</c>
    ///         read in <c>Clock.Zone</c>. Under <see cref="StoredTimes.Utc" /> it tells the next migration the column holds
    ///         UTC already: no step rewrites it from the wall clock.
    ///     </para>
    /// </remarks>
    public static PropertyBuilder<TMoment> StoredInUtc<TMoment>(this PropertyBuilder<TMoment> property)
        where TMoment : Moment?
    {
        ArgumentNullException.ThrowIfNull(property);

        property.Metadata.SetAnnotation(MomentsInUtc.StoredInUtc, true);
        return property;
    }
}
