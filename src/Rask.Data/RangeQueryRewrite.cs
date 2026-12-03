using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     Reads a <see cref="DayRange{TDay}" /> or a <see cref="MomentRange{TMoment}" /> in a query as the comparisons of its
///     two columns: <c>Where(f =&gt; f.Vehicle.Refund!.Contains(f.At))</c> is
///     <c>RefundFrom &lt;= day AND (RefundTo IS NULL OR day &lt;= RefundTo)</c>, the moment's day read in <see cref="Clock.Zone" />.
/// </summary>
/// <remarks>
///     <para>
///         A day range holds the whole of its last day: a moment is in it when its day is, which the moment's own
///         <c>.Day</c> translation reads on every provider. A moment range is half-open, <c>From &lt;= at AND (To IS NULL OR
///         at &lt; To)</c>, its ends compared as the UTC instants the columns keep. <c>Overlaps</c> is the same two
///         comparisons crossed, an open end reaching every later day or instant.
///     </para>
///     <para>
///         The range may be a row's columns or a value the query was handed (<c>report.Period.Contains(f.At)</c>), whose ends
///         then become parameters. Outside a query, the methods are the range's own.
///     </para>
/// </remarks>
internal sealed class RangeQueryRewrite : ExpressionVisitor, IQueryExpressionInterceptor
{
    /// <summary>The one instance: it holds nothing.</summary>
    public static readonly RangeQueryRewrite Instance = new();

    private static readonly PropertyInfo DayValue = typeof(Day).GetProperty(nameof(Day.Value))!;
    private static readonly PropertyInfo MomentDay = typeof(Moment).GetProperty(nameof(Moment.Day))!;
    private static readonly PropertyInfo MomentUtc = typeof(Moment).GetProperty(nameof(Moment.Utc))!;

    private RangeQueryRewrite()
    {
    }

    public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData) => Visit(queryExpression);

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        var definition = node.Method.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericTypeDefinition() : null;
        if (node is not { Object: { } instance, Arguments.Count: 1 } ||
            node.Method.Name is not (nameof(DayRange<>.Contains) or nameof(DayRange<>.Overlaps)) ||
            (definition != typeof(DayRange<>) && definition != typeof(MomentRange<>)))
        {
            return base.VisitMethodCall(node);
        }

        var range = Visit(instance);
        var argument = Visit(node.Arguments[0]);
        var overlaps = string.Equals(node.Method.Name, nameof(DayRange<>.Overlaps), StringComparison.Ordinal);
        if (definition == typeof(DayRange<>))
        {
            return overlaps ? Overlapping(range, argument, DayOf, Expression.LessThanOrEqual) : InDays(range, DayFrom(argument));
        }

        return overlaps ? Overlapping(range, argument, InstantOf, Expression.LessThan) : InTime(range, InstantFrom(argument));
    }

    // From <= day AND (To IS NULL OR day <= To): the whole last day is in.
    private static BinaryExpression InDays(Expression range, Expression day) =>
        Expression.AndAlso(
            Expression.LessThanOrEqual(DayOf(From(range)), day),
            Expression.OrElse(IsOpen(range), Expression.LessThanOrEqual(day, DayOf(To(range)))));

    // From <= at AND (To IS NULL OR at < To): half-open.
    private static BinaryExpression InTime(Expression range, Expression instant) =>
        Expression.AndAlso(
            Expression.LessThanOrEqual(InstantOf(From(range)), instant),
            Expression.OrElse(IsOpen(range), Expression.LessThan(instant, InstantOf(To(range)))));

    // (other.To IS NULL OR From ≤/< other.To) AND (To IS NULL OR other.From ≤/< To).
    private static BinaryExpression Overlapping(
        Expression range, Expression other, Func<Expression, Expression> end, Func<Expression, Expression, BinaryExpression> before) =>
        Expression.AndAlso(
            Expression.OrElse(IsOpen(other), before(end(From(range)), end(To(other)))),
            Expression.OrElse(IsOpen(range), before(end(From(other)), end(To(range)))));

    private static MemberExpression From(Expression range) => Expression.Property(range, End(range.Type, nameof(DayRange<>.From)));

    private static MemberExpression To(Expression range) => Expression.Property(range, End(range.Type, nameof(DayRange<>.To)));

    // The end of Rask's own range base the type derives from, a public property every range has.
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "From and To are public properties of DayRange<T> and MomentRange<T>, which the model maps as columns, so the trimmer keeps them.")]
    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "From and To are public properties of DayRange<T> and MomentRange<T>, which the model maps as columns, so the trimmer keeps them.")]
    private static PropertyInfo End(Type range, string name)
    {
        for (var type = range; type is not null; type = type.BaseType)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() is var definition &&
                (definition == typeof(DayRange<>) || definition == typeof(MomentRange<>)))
            {
                return type.GetProperty(name)!;
            }
        }

        throw new InvalidOperationException($"'{range.Name}' is no DayRange or MomentRange.");
    }

    private static BinaryExpression IsOpen(Expression range)
    {
        var to = To(range);
        return Expression.Equal(to, Expression.Constant(null, to.Type));
    }

    private static Expression DayOf(Expression day) => Expression.Property(day, DayValue);

    private static Expression InstantOf(Expression moment) => Expression.Property(moment, MomentUtc);

    // What a day range's Contains was handed, as the DateOnly it compares: a day itself, a Day's value, a Moment's day.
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

    // What a moment range's Contains was handed, as the instant it compares: an instant itself, or a Moment's.
    private static Expression InstantFrom(Expression argument) =>
        argument.Type == typeof(DateTimeOffset) ? argument : Expression.Property(argument, MomentUtc);
}
