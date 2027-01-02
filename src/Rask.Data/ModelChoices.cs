using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Rask.Core.Forms;
using Rask.Core.Querying;

namespace Rask.Data;

/// <summary>
///     A picker's rows read from a query: what <c>ModelQuery.Choices(…)</c> hands out, and what the
///     generated <c>X.Choice(id, …)</c>, <c>X.Choices(…)</c> and <c>X.ChoicePage(…)</c> read through.
/// </summary>
/// <remarks>
///     <para>
///         A page is the rows whose words hold what was typed, case and accents aside (<c>Loosely()</c>), in the app's text
///         order (the app's language, which its database orders every text column in), then by id so no row is on two
///         pages — and how many the search finds, and the picked rows, all read through one context: the tenant's filter
///         decides what is there, an archived row is offered on no page but named where it is held, so another tenant's id is answered with nothing.
///     </para>
///     <para>
///         The count is read only when the page does not say it: a first page shorter than it was asked to be is all
///         there is.
///     </para>
/// </remarks>
/// <typeparam name="TRow">The read face.</typeparam>
/// <typeparam name="TKey">The id's type.</typeparam>
internal sealed class ModelChoices<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRow, TKey> : IChoiceSource<TKey>, IReadsTables
    where TRow : class
    where TKey : notnull
{
    private static readonly MethodInfo LooselyMethod =
        ((MethodCallExpression)((Expression<Func<string, string>>)(s => s.Loosely())).Body).Method;


    // string.ToLower(), which EF Core writes as SQL's lower(): never run here, so no culture of this process applies.
    private static readonly MethodInfo ToLowerMethod = typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!;

    private static readonly MethodInfo ContainsText =
        ((MethodCallExpression)((Expression<Func<string, bool>>)(s => s.Contains(""))).Body).Method;

    private static readonly MethodInfo ContainsKey =
        ((MethodCallExpression)((Expression<Func<List<TKey>, TKey, bool>>)((list, key) => list.Contains(key))).Body).Method;

    private static readonly FieldInfo BoxedKeys = typeof(StrongBox<List<TKey>>).GetField(nameof(StrongBox<List<TKey>>.Value))!;

    private static readonly FieldInfo BoxedId = typeof(StrongBox<object>).GetField(nameof(StrongBox<object>.Value))!;

    private static readonly FieldInfo BoxedText = typeof(StrongBox<string>).GetField(nameof(StrongBox<string>.Value))!;

    private readonly ModelQuery<TRow> _rows;
    private readonly Expression<Func<TRow, TKey>> _id;
    private readonly Expression<Func<TRow, string>> _text;
    private readonly Expression<Func<TRow, string?>>? _detail;
    private readonly Expression<Func<TRow, ChoiceRow<TKey>>> _row;

    // `c => c.Id.Value`, the plain value of a typed id: the id itself, which its column is compared and ordered as, and how one is made of the value.
    private readonly Expression? _typed;
    private readonly ConstructorInfo? _ofValue;

    // What finds a row whose words the app makes, which the database cannot search or order by; null where it searches the words themselves.
    private readonly Expression<Func<TRow, string, bool>>? _search;

    internal ModelChoices(
        ModelQuery<TRow> rows, Expression<Func<TRow, TKey>> id, Expression<Func<TRow, string>> text, Expression<Func<TRow, string?>>? detail,
        Expression<Func<TRow, string, bool>>? search = null)
    {
        _search = search;
        _rows = rows;
        _id = id;
        _text = text;
        _detail = detail;
        _row = RowOf(id, text, detail);
        if (id.Body is MemberExpression { Expression: { } typed } && Nullable.GetUnderlyingType(typed.Type) is null && OfValue(typed.Type) is { } ofValue)
        {
            (_typed, _ofValue) = (typed, ofValue);
        }

        Question = QueryQuestion.Of(((IAskedQuery)rows).Asked, id, text, detail, search);
    }

    /// <inheritdoc />
    // Taken as the source is built, in the render that builds it: a list the query filters by that the page fills
    // afterwards is the next render's question, not this one's.
    public object? Question { get; }

    /// <inheritdoc />
    // Asked once rows are there and their list is opened, so not worked out in every render that builds a source.
    IReadOnlyList<Type> IReadsTables.Tables => TablesRead.Of(((IAskedQuery)_rows).Asked, _text, _detail, _search);

    /// <inheritdoc />
    public Task<ChoiceRowPage<TKey>> Page(
        string typed, int skip, int take, IReadOnlyCollection<TKey>? picked = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(typed);
        ArgumentOutOfRangeException.ThrowIfNegative(skip);
        ArgumentOutOfRangeException.ThrowIfNegative(take);

        var words = typed.Trim();

        // Read with the archived rows, so a row the picker holds is named whatever became of it; the page offers only
        // what the query lists — never an archived row, unless the query asked for them.
        return _rows.WithArchived().Read(
            async (context, held, token) =>
            {
                var rows = ArchivedRowsFilter.Apply(held, context, _rows.ArchivedMode);
                var found = words.Length == 0 ? rows : rows.Where(Found(words, context));
                var page = await Ordered(found).Skip(skip).Take(take).Select(_row).ToListAsync(token).ConfigureAwait(false);
                var total = skip == 0 && page.Count < take ? page.Count : await found.CountAsync(token).ConfigureAwait(false);
                var chosen = picked is { Count: > 0 } ? await Picked(held, picked, token).ConfigureAwait(false) : [];
                return new ChoiceRowPage<TKey>(page, total, chosen);
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task<ChoiceRow<TKey>?> Find(TKey id, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(id);

        // The row a form holds is named even once it is archived: what the record points at still reads.
        return _rows.WithArchived().Read(
            async (_, rows, token) =>
            {
                // The id bounds it to one: a limit with no order is one EF Core warns of.
                var found = await rows.Where(Holds([id])).Select(_row).ToListAsync(token).ConfigureAwait(false);
                return found.Count == 0 ? (ChoiceRow<TKey>?)null : found[0];
            },
            cancellationToken);
    }

    // The picked rows there are, in the order they were asked for.
    private async Task<List<ChoiceRow<TKey>>> Picked(IQueryable<TRow> rows, IReadOnlyCollection<TKey> picked, CancellationToken cancellationToken)
    {
        var ids = picked.Distinct().ToList();
        var found = await rows.Where(Holds(ids)).Select(_row).ToListAsync(cancellationToken).ConfigureAwait(false);
        var byId = found.ToDictionary(static row => row.Id);
        return [.. ids.Where(byId.ContainsKey).Select(id => byId[id])];
    }

    // row => ids.Contains(row.Id), the list a parameter of the SQL.
    private Expression<Func<TRow, bool>> Holds(List<TKey> ids) =>
        Expression.Lambda<Func<TRow, bool>>(
            _typed is null
                ? Expression.Call(Expression.Field(Expression.Constant(new StrongBox<List<TKey>>(ids)), BoxedKeys), ContainsKey, _id.Body)
                : ids.Select(IsOf).DefaultIfEmpty(Expression.Constant(false)).Aggregate(Expression.OrElse),
            _id.Parameters);

    // row.Id == the id of that value, a parameter of the SQL.
    private Expression IsOf(TKey value) =>
        Expression.Equal(_typed!, Expression.Convert(Expression.Field(Expression.Constant(new StrongBox<object>(_ofValue!.Invoke([value]))), BoxedId), _typed!.Type));

    [UnconditionalSuppressMessage("Trimming", "IL2070", Justification = "A typed id a read face has is made of its value by the converter its column is mapped through, so the constructor is kept.")]
    private static ConstructorInfo? OfValue(Type type) => TypedIds.Is(type) ? type.GetConstructor([typeof(TKey)]) : null;

    // Whether the context compares text case and accents aside (Loosely()): what SearchTextConvention translates.
    private static bool Loosens(DbContext context) =>
        string.Equals(context.Database.ProviderName, ProviderNames.SqlServer, StringComparison.Ordinal) ||
        context.GetService<IDbContextOptions>().Extensions.OfType<ITextCollationEnforcer>().Any();

    // row => row.Text.Loosely().Contains(words) || row.Detail.Loosely().Contains(words): case and accents aside where the
    // provider knows how, as a search of a list in memory looks ("kovacs" finds "Kovács"); else case aside, by ToLower.
    private Expression<Func<TRow, bool>> Holding(string words, bool loosely)
    {
        var row = _text.Parameters[0];
        var typed = Expression.Field(
            Expression.Constant(new StrongBox<string>(loosely ? words : words.ToLowerInvariant())), BoxedText);

        Expression Holds(Expression text) =>
            Expression.Call(loosely ? Expression.Call(LooselyMethod, text) : Expression.Call(text, ToLowerMethod), ContainsText, typed);

        Expression held = Holds(_text.Body);
        if (_detail is not null)
        {
            var detail = ReplacingExpressionVisitor.Replace(_detail.Parameters[0], row, _detail.Body);
            held = Expression.OrElse(held, Expression.AndAlso(Expression.NotEqual(detail, Expression.Constant(null, typeof(string))), Holds(detail)));
        }

        return Expression.Lambda<Func<TRow, bool>>(held, row);
    }

    private Expression<Func<TRow, bool>> Found(string words, DbContext context) =>
        _search is { } search ? GivenFilter.OfText(words, search)! : Holding(words, Loosens(context));

    // By the words, in the app's language — the order its database compares text in — then by the id; words made in the app leave the query's
    // own order.
    private IQueryable<TRow> Ordered(IQueryable<TRow> rows)
    {
        if (_search is not null)
        {
            return RowPaging.Stable(rows);
        }

        var byWords = rows.OrderBy(_text);
        return _typed is null ? byWords.ThenBy(_id) : byWords.ThenBy(Expression.Lambda<Func<TRow, object>>(Expression.Convert(_typed, typeof(object)), _id.Parameters));
    }

    // row => new ChoiceRow<TKey>(row.Id, row.Text, row.Detail), over the one row parameter.
    private static Expression<Func<TRow, ChoiceRow<TKey>>> RowOf(
        Expression<Func<TRow, TKey>> id, Expression<Func<TRow, string>> text, Expression<Func<TRow, string?>>? detail)
    {
        var row = id.Parameters[0];
        var constructor = typeof(ChoiceRow<TKey>).GetConstructor([typeof(TKey), typeof(string), typeof(string)])!;
        return Expression.Lambda<Func<TRow, ChoiceRow<TKey>>>(
            Expression.New(
                constructor,
                id.Body,
                ReplacingExpressionVisitor.Replace(text.Parameters[0], row, text.Body),
                detail is null
                    ? Expression.Constant(null, typeof(string))
                    : ReplacingExpressionVisitor.Replace(detail.Parameters[0], row, detail.Body)),
            row);
    }
}
