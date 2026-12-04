using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     Reads a <see cref="DateRange" /> in a query as the comparisons of its two columns:
///     <c>Where(p =&gt; p.Dates.Contains(note.On))</c> is <c>DatesFrom &lt;= @on AND @on &lt;= DatesTo</c>, and
///     <c>Where(n =&gt; range.Contains(n.On))</c> is <c>@from &lt;= On AND On &lt;= @to</c> — no function over a column,
///     so an index on it serves the query.
/// </summary>
/// <remarks>
///     <para>
///         A date range holds the whole of its last day: a moment is in it when its day in <see cref="Clock.Zone" /> is,
///         which the moment's own <c>.Day</c> translation reads on every provider. <c>Overlaps</c> is the same two
///         comparisons crossed, <c>From &lt;= other.To AND other.From &lt;= To</c>.
///     </para>
///     <para>
///         A <see cref="ShiftedDateRange" /> — <c>days.StartingAt(new TimeOnly(6, 0))</c> — is a window the query was handed:
///         <c>window.Contains(f.Moment)</c> is <c>Moment &gt;= @start AND Moment &lt; @end</c>, the two instants it starts and
///         ends at, as the column keeps them in UTC.
///     </para>
///     <para>
///         The range may be a row's columns or a value the query was handed, whose ends then become parameters. Outside
///         a query, the methods are the range's own.
///     </para>
/// </remarks>
internal sealed class RangeQueryRewrite : ExpressionVisitor, IQueryExpressionInterceptor
{
    /// <summary>The one instance: it holds nothing.</summary>
    public static readonly RangeQueryRewrite Instance = new();

    private static readonly PropertyInfo DayValue = typeof(Day).GetProperty(nameof(Day.Value))!;
    private static readonly PropertyInfo MomentDay = typeof(Moment).GetProperty(nameof(Moment.Day))!;
    private static readonly PropertyInfo MomentUtc = typeof(Moment).GetProperty(nameof(Moment.Utc))!;
    private static readonly PropertyInfo From = typeof(DateRange).GetProperty(nameof(DateRange.From))!;
    private static readonly PropertyInfo To = typeof(DateRange).GetProperty(nameof(DateRange.To))!;
    private static readonly PropertyInfo WindowStart = typeof(ShiftedDateRange).GetProperty(nameof(ShiftedDateRange.Start))!;
    private static readonly PropertyInfo WindowEnd = typeof(ShiftedDateRange).GetProperty(nameof(ShiftedDateRange.End))!;

    private RangeQueryRewrite()
    {
    }

    public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData) => Visit(queryExpression);

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node is not { Object: { } instance, Arguments.Count: 1 })
        {
            return base.VisitMethodCall(node);
        }

        if (node.Method.DeclaringType == typeof(DateRange) &&
            node.Method.Name is nameof(DateRange.Contains) or nameof(DateRange.Overlaps))
        {
            var range = Visit(instance);
            var argument = Visit(node.Arguments[0]);
            return string.Equals(node.Method.Name, nameof(DateRange.Overlaps), StringComparison.Ordinal)
                ? Overlapping(range, argument)
                : InDays(range, DayFrom(argument));
        }

        if (node.Method.DeclaringType == typeof(ShiftedDateRange) &&
            string.Equals(node.Method.Name, nameof(ShiftedDateRange.Contains), StringComparison.Ordinal))
        {
            return InWindow(Visit(instance), InstantFrom(Visit(node.Arguments[0])));
        }

        return base.VisitMethodCall(node);
    }

    // From <= day AND day <= To: the whole last day is in.
    private static BinaryExpression InDays(Expression range, Expression day) =>
        Expression.AndAlso(
            Expression.LessThanOrEqual(Expression.Property(range, From), day),
            Expression.LessThanOrEqual(day, Expression.Property(range, To)));

    // From <= other.To AND other.From <= To: ranges that meet on one day overlap.
    private static BinaryExpression Overlapping(Expression range, Expression other) =>
        Expression.AndAlso(
            Expression.LessThanOrEqual(Expression.Property(range, From), Expression.Property(other, To)),
            Expression.LessThanOrEqual(Expression.Property(other, From), Expression.Property(range, To)));

    // Start <= at AND at < End: half-open, a moment at the next day's start is the next window's.
    private static BinaryExpression InWindow(Expression window, Expression instant) =>
        Expression.AndAlso(
            Expression.LessThanOrEqual(Expression.Property(window, WindowStart), instant),
            Expression.LessThan(instant, Expression.Property(window, WindowEnd)));

    // What Contains was handed, as the DateOnly it compares: a day itself, a Day's value, a Moment's day.
    private static Expression DayFrom(Expression argument)
    {
        if (argument.Type == typeof(DateOnly))
        {
            return argument;
        }

        return typeof(Moment).IsAssignableFrom(argument.Type)
            ? Expression.Property(argument, MomentDay)
            : Expression.Property(argument, DayValue);
    }

    // What a window's Contains was handed, as the instant it compares: an instant itself, or a Moment's.
    private static Expression InstantFrom(Expression argument) =>
        argument.Type == typeof(DateTimeOffset) ? argument : Expression.Property(argument, MomentUtc);
}
