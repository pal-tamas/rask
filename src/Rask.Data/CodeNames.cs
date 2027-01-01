using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;
using Rask.Core.Globalization;

namespace Rask.Data;

/// <summary>
///     A country or a currency by its name in a query, where the column holds its code: <c>OrderBy(i =&gt; i.Country)</c> and
///     <c>OrderBy(i =&gt; i.Country.DisplayName())</c> come in the order the reader's language puts the names in, and
///     <c>Where(i =&gt; i.Country.DisplayName().Contains(typed))</c> reads the names themselves.
/// </summary>
/// <remarks>
///     The database has no names, so they are written into the statement: a <c>CASE</c> of the codes, each to its name's place or to its name.
///     The language is written into the query first (<see cref="Written" />), where EF Core still tells one query from another by it, so a
///     statement made for one reader's language is never another's.
/// </remarks>
internal static class CodeNames
{
    private static readonly MethodInfo CountryPlace = Of(static () => Place((Country)null!, ""));
    private static readonly MethodInfo CurrencyPlace = Of(static () => Place((Currency)null!, ""));
    private static readonly MethodInfo CountryNamed = Of(static () => Named((Country)null!, ""));
    private static readonly MethodInfo CurrencyNamed = Of(static () => Named((Currency)null!, ""));
    private static readonly MethodInfo CountryName = typeof(Country).GetMethod(nameof(Country.DisplayName))!;
    private static readonly MethodInfo CurrencyName = typeof(Currency).GetMethod(nameof(Currency.DisplayName))!;

    /// <summary><paramref name="query" /> with the reader's language in every order by, and every condition on, a country or a currency.</summary>
    internal static Expression Written(Expression query) => new Writer(RaskCulture.Current.Name).Visit(query);

    // What the writer puts into a query and the translator writes as SQL. They answer with the type they were asked in place of, so the order's
    // key keeps its type; what the database orders by is the name's place.
    private static Country Place(Country code, string culture) => throw Unrun(code, culture);

    private static Currency Place(Currency code, string culture) => throw Unrun(code, culture);

    private static string Named(Country code, string culture) => throw Unrun(code, culture);

    private static string Named(Currency code, string culture) => throw Unrun(code, culture);

    private static InvalidOperationException Unrun(object code, string culture) =>
        new($"The name of {code} in '{culture}' is the database's to write: this runs in a query alone.");

    private static MethodInfo Of<T>(Expression<Func<T>> call) => ((MethodCallExpression)call.Body).Method;

    // Puts the language in: an order by the place of the name, a condition by the name.
    private sealed class Writer(string culture) : ExpressionVisitor
    {
        // Inside what a row is made into: a name there is the app's to say once the row is read, in one CASE less.
        private bool _made;

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method == CountryName || node.Method == CurrencyName)
            {
                if (_made || !IsOwn(node))
                {
                    return base.VisitMethodCall(node);
                }

                var named = node.Method == CountryName ? CountryNamed : CurrencyNamed;
                return Expression.Call(named, Visit(node.Object)!, Expression.Constant(culture));
            }

            if (node.Method.DeclaringType != typeof(Queryable) && node.Method.DeclaringType != typeof(Enumerable))
            {
                return base.VisitMethodCall(node);
            }

            return node.Method.Name switch
            {
                nameof(Queryable.OrderBy) or nameof(Queryable.OrderByDescending) or nameof(Queryable.ThenBy) or nameof(Queryable.ThenByDescending)
                    when node.Arguments.Count == 2 => node.Update(null, [Visit(node.Arguments[0]), Ordered(node.Arguments[1])]),
                nameof(Queryable.Select) => Made(node),
                _ => base.VisitMethodCall(node),
            };
        }

        private MethodCallExpression Made(MethodCallExpression node)
        {
            var rows = Visit(node.Arguments[0]);
            var outside = _made;
            _made = true;
            try
            {
                return node.Update(null, [rows, .. node.Arguments.Skip(1).Select(argument => Visit(argument))]);
            }
            finally
            {
                _made = outside;
            }
        }

        // `i => i.Country`, `i => i.Country.DisplayName()`, `i => (object)i.Country`: the key by the name's place.
        private Expression Ordered(Expression key)
        {
            var quoted = key is UnaryExpression { NodeType: ExpressionType.Quote };
            if ((quoted ? ((UnaryExpression)key).Operand : key) is not LambdaExpression by)
            {
                return Visit(key);
            }

            var boxed = by.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert && convert.Type == typeof(object);
            var ordered = PlaceOf(boxed ? ((UnaryExpression)by.Body).Operand : by.Body);
            if (ordered is null)
            {
                return Visit(key);
            }

            // A name is a text: EF Core orders by what the call is written as, and is told the key's own type.
            Expression body = ordered.Type == by.Body.Type ? ordered : Expression.Convert(ordered, by.Body.Type);
            var lambda = Expression.Lambda(by.Type, body, by.Parameters);
            return quoted ? Expression.Quote(lambda) : lambda;
        }

        private MethodCallExpression? PlaceOf(Expression key)
        {
            if (key is MethodCallExpression { Object: { } named } call && (call.Method == CountryName || call.Method == CurrencyName) && IsOwn(call))
            {
                key = named;
                var place = PlaceOf(key)!;
                return Expression.Call(TextOfPlace, Expression.Convert(place, typeof(object)));
            }

            if (key.Type != typeof(Country) && key.Type != typeof(Currency))
            {
                return null;
            }

            return Expression.Call(key.Type == typeof(Country) ? CountryPlace : CurrencyPlace, Visit(key), Expression.Constant(culture));
        }

        // Said in the reader's language: a culture of the page's own is not this query's to write.
        private static bool IsOwn(MethodCallExpression named) =>
            named.Arguments[0] is ConstantExpression { Value: null } or DefaultExpression;
    }

    private static readonly MethodInfo TextOfPlace = Of(static () => AsText(""));

    private static string AsText(object place) => throw Unrun(place, "");

    /// <summary>Writes the two as a <c>CASE</c> of every code.</summary>
    internal sealed class Translator(ISqlExpressionFactory sql, IRelationalTypeMappingSource typeMappings) : IMethodCallTranslatorPlugin, IMethodCallTranslator
    {
        public IEnumerable<IMethodCallTranslator> Translators => [this];

        public SqlExpression? Translate(
            SqlExpression? instance, MethodInfo method, IReadOnlyList<SqlExpression> arguments, IDiagnosticsLogger<DbLoggerCategory.Query> logger)
        {
            if (method == TextOfPlace)
            {
                return arguments[0];
            }

            var isPlace = method == CountryPlace || method == CurrencyPlace;
            if (!isPlace && method != CountryNamed && method != CurrencyNamed)
            {
                return null;
            }

            var code = arguments[0];
            var culture = CultureInfo.GetCultureInfo((string)((SqlConstantExpression)arguments[1]).Value!);
            var names = method.GetParameters()[0].ParameterType == typeof(Country)
                ? Country.SupportedValues.Select(country => (Code: (object)country, Name: country.DisplayName(culture)))
                : Currency.SupportedValues.Select(currency => (Code: (object)currency, Name: currency.DisplayName(culture)));
            var type = isPlace ? typeof(int) : typeof(string);
            var mapping = typeMappings.FindMapping(type)!;
            var whens = names.OrderBy(static one => one.Name, TextOrder.In(culture.Name))
                .Select((one, place) => new CaseWhenClause(
                    new SqlConstantExpression(one.Code, one.Code.GetType(), code.TypeMapping),
                    new SqlConstantExpression(isPlace ? place + 1 : one.Name, type, mapping)));
            return sql.Case(code, [.. whens], new SqlConstantExpression(isPlace ? 0 : null, type, mapping));
        }
    }
}
