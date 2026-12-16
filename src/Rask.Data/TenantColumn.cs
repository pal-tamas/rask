using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The <c>TenantId</c> column of a table that declares <c>public BelongsTo&lt;Tenant&gt; Tenant { get; }</c>, in the
///     tenant's key type: its query filter and the value an insert is stamped with.
/// </summary>
/// <remarks>
///     <para>
///         The tenant's key decides — <c>Guid?</c>, <c>int?</c>, <c>long?</c>, a <c>string</c> (the Guid's text,
///         <see cref="TextOf" />), or the tenant's own typed id over one of them (<see cref="ITypedTenantColumn" />). The
///         framework goes on carrying the tenant as a
///         <see cref="Guid" /> everywhere else; an integer column compares against, and is stamped with, the
///         number that <see cref="Guid" /> carries (<see cref="TenantNumber" />).
///     </para>
///     <para>
///         A tenant that is not a number, met by a table that keeps one, is REFUSED rather than compared: there
///         is no integer it could honestly be, and a guess is how one customer reads another's rows.
///     </para>
/// </remarks>
internal static class TenantColumn
{
    // EF.Property<T>(entity, "TenantId") per supported type, and the readers the filter calls — each captured
    // from a real expression rather than through MakeGenericMethod, so the trimmer can follow all of them.
    private static readonly MethodInfo StoredGuid =
        Call((Expression<Func<object, Guid?>>)(e => EF.Property<Guid?>(e, Columns.TenantId)));

    private static readonly MethodInfo StoredInt32 =
        Call((Expression<Func<object, int?>>)(e => EF.Property<int?>(e, Columns.TenantId)));

    private static readonly MethodInfo StoredInt64 =
        Call((Expression<Func<object, long?>>)(e => EF.Property<long?>(e, Columns.TenantId)));

    private static readonly MethodInfo StoredText =
        Call((Expression<Func<object, string?>>)(e => EF.Property<string?>(e, Columns.TenantId)));

    private static readonly MethodInfo UnrestrictedReader =
        Call((Expression<Func<ITenantScoped, int?>>)(scope => AcrossMarker(scope)));

    // EF.Parameter around the marker: without it EF Core evaluates the whole `marker == null` up front and binds the
    // answer as ONE bool parameter, which stays in the SQL as `@p OR …`. As a parameter of its own, the NULL test is
    // left to EF Core's SQL processor, which folds it from the value.
    private static readonly MethodInfo AsParameter =
        Call((Expression<Func<int?, int?>>)(marker => EF.Parameter(marker)));

    private static readonly MethodInfo NoneReader =
        Call((Expression<Func<ITenantScoped, int?>>)(scope => NoneMarker(scope)));

    private static readonly MethodInfo AccountUnrestrictedReader =
        Call((Expression<Func<ITenantScoped, int?>>)(scope => AccountAcrossMarker(scope)));

    private static readonly MethodInfo AccountGuidReader =
        Call((Expression<Func<ITenantScoped, string, Guid?>>)((scope, table) => AccountGuid(scope, table)));

    private static readonly MethodInfo AccountInt32Reader =
        Call((Expression<Func<ITenantScoped, string, int?>>)((scope, table) => AccountInt32(scope, table)));

    private static readonly MethodInfo AccountInt64Reader =
        Call((Expression<Func<ITenantScoped, string, long?>>)((scope, table) => AccountInt64(scope, table)));

    private static readonly MethodInfo AccountTextReader =
        Call((Expression<Func<ITenantScoped, string, string?>>)((scope, table) => AccountText(scope, table)));

    private static readonly MethodInfo GuidReader =
        Call((Expression<Func<ITenantScoped, string, Guid?>>)((scope, table) => CurrentGuid(scope, table)));

    private static readonly MethodInfo Int32Reader =
        Call((Expression<Func<ITenantScoped, string, int?>>)((scope, table) => CurrentInt32(scope, table)));

    private static readonly MethodInfo Int64Reader =
        Call((Expression<Func<ITenantScoped, string, long?>>)((scope, table) => CurrentInt64(scope, table)));

    private static readonly MethodInfo TextReader =
        Call((Expression<Func<ITenantScoped, string, string?>>)((scope, table) => CurrentText(scope, table)));

    // The typed ids a tenant is kept in, by the id: registered with the tenant, for the whole process — a column type
    // is a fact of the model, not of the work in flight.
    private static readonly ConcurrentDictionary<Type, ITypedTenantColumn> Typed = new();

    /// <summary>Makes <paramref name="column" />'s typed id one a tenant-scoped table may keep its tenant in.</summary>
    internal static void Know(ITypedTenantColumn column) => Typed[column.Key] = column;

    /// <summary>The typed column <paramref name="type" /> — the id, or the id nullable — is, or null.</summary>
    internal static ITypedTenantColumn? TypedFor(Type type) =>
        Typed.GetValueOrDefault(Nullable.GetUnderlyingType(type) ?? type);

    /// <summary>
    ///     The type a battery table that follows <paramref name="column" /> keeps: the value a typed id holds, else the
    ///     column itself.
    /// </summary>
    internal static Type ValueColumnOf(Type column) => TypedFor(column)?.Value ?? column;

    /// <summary>A stored typed id as the <see cref="Guid" /> the framework carries, or null when it is no tenant's id.</summary>
    internal static Guid? TypedCarried(object stored) => TypedFor(stored.GetType())?.Carried(stored);

    /// <summary>
    ///     A stored <c>TenantId</c> of any type a tenant is kept in — a <see cref="Guid" />, a number, the tenant's typed
    ///     id — as the <see cref="Guid" /> the framework carries, or null for none.
    /// </summary>
    internal static Guid? Carried(object? stored) => stored switch
    {
        null => null,
        Guid tenant => tenant,
        int number => TenantNumber.ToGuid(number),
        long number => TenantNumber.ToGuid(number),
        string text => Text(text),
        _ => TypedCarried(stored),
    };

    /// <summary>The type <paramref name="entityType" /> keeps its tenant in: what it declared, or <c>Guid?</c>.</summary>
    /// <exception cref="InvalidOperationException">It declared a <c>TenantId</c> of a type no tenant is kept in.</exception>
    internal static Type TypeFor(IReadOnlyEntityType entityType) =>
        Supported(entityType.FindProperty(Columns.TenantId)?.ClrType, entityType.ClrType);

    /// <summary>The same answer read off the class, for a read face built with no write model to mirror.</summary>
    internal static Type TypeFor([DynamicallyAccessedMembers(DataTrimming.Entity)] Type clrType) =>
        Supported(clrType.GetProperty(Columns.TenantId)?.PropertyType, clrType);

    /// <summary>
    ///     <c>e =&gt; unrestricted || (e.TenantId != null &amp;&amp; e.TenantId == current)</c>, with the tenant read
    ///     through <paramref name="context" /> so EF Core reads it per query instead of baking the first one into the model.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The <c>unrestricted</c> arm is what makes <c>Tenant.Across()</c> mean "every tenant" rather
    ///         than "the rows nobody owns".
    ///     </para>
    ///     <para>
    ///         The <c>!= null</c> arm is not redundant. EF Core compares a column with a null parameter as
    ///         <c>IS NULL</c>, so without it a read that names no tenant would return exactly the rows that
    ///         belong to none — and a table that already existed may well hold some.
    ///     </para>
    ///     <para>
    ///         The <c>unrestricted</c> arm is a NULL test of a parameter (<see cref="AcrossMarker" />), which EF Core
    ///         folds to TRUE or FALSE from the parameter's value before the SQL is written, and caches one SQL text for
    ///         each: under <c>Tenant.Across()</c> the filter is gone, in a tenant it is the plain equality, and
    ///         neither carries <c>@flag = 1 OR TenantId = @t</c>, a catch-all SQL Server cannot seek an index with. It was
    ///         <c>EF.Constant</c> until EF Core 11, which refuses that in a query filter; the tenant itself, which SQL
    ///         Server also had inlined per tenant against plan sniffing, is a parameter now.
    ///     </para>
    /// </remarks>
    internal static LambdaExpression BuildFilter(Type clrType, Type column, DbContext context)
    {
        var entity = Expression.Parameter(clrType, "e");
        var scope = Expression.Convert(Expression.Constant(context), typeof(ITenantScoped));
        var (stored, current) = ReadersFor(column, entity, scope, Expression.Constant(clrType.Name));

        var owned = Expression.AndAlso(
            Expression.NotEqual(stored, Expression.Constant(null, column)),
            Expression.Equal(stored, current));

        return Expression.Lambda(Expression.OrElse(UnrestrictedArm(context), owned), entity);
    }

    /// <summary>
    ///     The account face's filter: <c>e =&gt; unrestricted || (none &amp;&amp; e.TenantId == null) || (e.TenantId != null
    ///     &amp;&amp; e.TenantId == current)</c> — the tenant in flight's users, every user under <c>Tenant.Across()</c>, and
    ///     inside <c>Tenant.None()</c> the users of no tenant, where a table of the tenant refuses.
    /// </summary>
    /// <param name="clrType">The account's read face.</param>
    /// <param name="column">The type the account keeps its tenant in.</param>
    /// <param name="context">The read context, read per query as in <see cref="BuildFilter" />.</param>
    /// <remarks>
    ///     Every reader takes the context, which EF Core reads per query; each looks at <c>Tenant.None()</c> before it
    ///     asks the context, which refuses there.
    /// </remarks>
    internal static LambdaExpression BuildAccountFilter(Type clrType, Type column, DbContext context)
    {
        var entity = Expression.Parameter(clrType, "e");
        var scope = Expression.Convert(Expression.Constant(context), typeof(ITenantScoped));
        var table = Expression.Constant(clrType.Name);
        var name = Expression.Constant(Columns.TenantId);
        var (stored, current) = TypedFor(column) is { } typed
            ? (Expression.Call(typed.Stored, entity, name), typed.CurrentForAccount(scope, table))
            : AccountReadersFor(column, entity, name, scope, table);

        var unrestricted = Expression.Equal(
            Expression.Call(AsParameter, Expression.Call(AccountUnrestrictedReader, scope)), Expression.Constant(null, typeof(int?)));
        var nobodys = Expression.AndAlso(
            Expression.Equal(Expression.Call(AsParameter, Expression.Call(NoneReader, scope)), Expression.Constant(null, typeof(int?))),
            Expression.Equal(stored, Expression.Constant(null, column)));
        var owned = Expression.AndAlso(
            Expression.NotEqual(stored, Expression.Constant(null, column)),
            Expression.Equal(stored, current));

        return Expression.Lambda(Expression.OrElse(unrestricted, Expression.OrElse(nobodys, owned)), entity);
    }

    /// <summary>NULL inside <c>Tenant.None()</c>, 1 otherwise: folded by EF Core like <see cref="AcrossMarker" />.</summary>
    internal static int? NoneMarker(ITenantScoped scope)
    {
        _ = scope;
        return TenantInFlight.IsCleared ? null : 1;
    }

    /// <summary><see cref="AcrossMarker" />, and 1 inside <c>Tenant.None()</c>, which spans no tenant.</summary>
    internal static int? AccountAcrossMarker(ITenantScoped scope) => TenantInFlight.IsCleared ? 1 : AcrossMarker(scope);

    internal static Guid? AccountGuid(ITenantScoped scope, string table) =>
        TenantInFlight.IsCleared ? null : CurrentGuid(scope, table);

    internal static int? AccountInt32(ITenantScoped scope, string table) =>
        TenantInFlight.IsCleared ? null : CurrentInt32(scope, table);

    internal static long? AccountInt64(ITenantScoped scope, string table) =>
        TenantInFlight.IsCleared ? null : CurrentInt64(scope, table);

    internal static string? AccountText(ITenantScoped scope, string table) =>
        TenantInFlight.IsCleared ? null : CurrentText(scope, table);

    private static (Expression Stored, Expression Current) AccountReadersFor(
        Type column, ParameterExpression entity, Expression name, Expression scope, Expression table)
    {
        if (column == typeof(int?))
        {
            return (Expression.Call(StoredInt32, entity, name), Expression.Call(AccountInt32Reader, scope, table));
        }

        if (column == typeof(string))
        {
            return (Expression.Call(StoredText, entity, name), Expression.Call(AccountTextReader, scope, table));
        }

        return column == typeof(long?)
            ? (Expression.Call(StoredInt64, entity, name), Expression.Call(AccountInt64Reader, scope, table))
            : (Expression.Call(StoredGuid, entity, name), Expression.Call(AccountGuidReader, scope, table));
    }

    /// <summary>
    ///     The <c>unrestricted</c> arm every tenant filter opens with: true under <c>Tenant.Across()</c>, and
    ///     folded away by EF Core either way (<see cref="AcrossMarker" />).
    /// </summary>
    internal static Expression UnrestrictedArm(DbContext context) =>
        Expression.Equal(
            Expression.Call(
                AsParameter,
                Expression.Call(UnrestrictedReader, Expression.Convert(Expression.Constant(context), typeof(ITenantScoped)))),
            Expression.Constant(null, typeof(int?)));

    /// <summary>
    ///     What an insert into <paramref name="table" /> with no tenant of its own is stamped with: the tenant in flight,
    ///     or none inside <c>Tenant.None()</c> — a row that belongs to no tenant, as an administrator's does.
    /// </summary>
    /// <param name="column">The table's <c>TenantId</c>: its type says what the tenant is kept as, and whether it may be null.</param>
    /// <param name="table">The table, as a refusal names it.</param>
    /// <returns>The value to stamp, or null for a row of no tenant.</returns>
    /// <exception cref="InvalidOperationException">
    ///     No tenant is in flight, <c>Tenant.Across()</c> is open, or <c>Tenant.None()</c> is open and the column is required.
    /// </exception>
    internal static object? InFlight(IReadOnlyProperty column, string table)
    {
        if (TenantInFlight.IsAcrossTenants)
        {
            throw new InvalidOperationException(
                $"'{table}' is tenant-scoped and is being inserted inside " +
                $"{TenantInFlight.Named}.Across(), which says which tenant it belongs to for nobody. Set TenantId on the row, " +
                $"or open {TenantInFlight.Named}.Use(id) around the insert" +
                (column.IsNullable
                    ? $" — or {TenantInFlight.Named}.None() when the row belongs to no tenant, as an administrator does."
                    : "."));
        }

        // Tenant.None() says the work is for no tenant, so a row it inserts belongs to none: the column stays NULL, which
        // every tenant's filter leaves out and Tenant.Across() reads.
        if (TenantInFlight.IsCleared)
        {
            if (!column.IsNullable)
            {
                throw new InvalidOperationException(
                    $"'{table}' is being inserted inside {TenantInFlight.Named}.None(), which says it belongs to no tenant, " +
                    "and its TenantId is required. Open " +
                    $"{TenantInFlight.Named}.Use(id) around the insert to give it its tenant, or leave the column optional " +
                    "(no IsRequired()) when a row of no tenant is one it holds.");
            }

            return null;
        }

        return ValueFor(TenantInFlight.RequiredKey, column.ClrType, table);
    }

    /// <summary>What an insert into <paramref name="table" /> is stamped with for <paramref name="tenant" />.</summary>
    /// <exception cref="InvalidOperationException">The column keeps a number and the tenant is not one.</exception>
    /// <exception cref="MissingTenantException"><paramref name="tenant" /> is the value that stands for no tenant.</exception>
    internal static object ValueFor(Guid tenant, Type column, string table)
    {
        // The value a read with no tenant compares against is not a tenant, so it is never written as one.
        if (tenant == TenantInFlight.Nobody)
        {
            throw MissingTenantException.ForWrite(table);
        }

        if (column == typeof(int?))
        {
            return Int32(tenant, table);
        }

        if (column == typeof(long?))
        {
            return Int64(tenant, table);
        }

        if (column == typeof(string))
        {
            return TextOf(tenant);
        }

        return TypedFor(column) is { } typed ? typed.ValueFor(tenant, table) : tenant;
    }

    /// <summary><paramref name="tenant" /> as the <typeparamref name="TValue" /> a column keeps it in.</summary>
    /// <typeparam name="TValue">A <see cref="Guid" />, an <see cref="int" /> or a <see cref="long" />.</typeparam>
    /// <exception cref="InvalidOperationException">The column keeps a number and the tenant is not one.</exception>
    internal static TValue ValueAs<TValue>(Guid tenant, string table)
        where TValue : struct
    {
        if (typeof(TValue) == typeof(int))
        {
            return (TValue)(object)Int32(tenant, table);
        }

        return typeof(TValue) == typeof(long) ? (TValue)(object)Int64(tenant, table) : (TValue)(object)tenant;
    }

    internal static bool Unrestricted(ITenantScoped scope) => scope.CurrentTenant is null;

    /// <summary>
    ///     NULL under <c>Tenant.Across()</c>, 1 otherwise: the filter asks <c>@marker IS NULL</c>, which EF Core
    ///     answers from the parameter's value and folds away, where a bool parameter would stay in the SQL as an OR.
    /// </summary>
    internal static int? AcrossMarker(ITenantScoped scope) => Unrestricted(scope) ? null : 1;

    // The table is unused here and taken all the same: three readers of one shape are one call in the filter.
    internal static Guid? CurrentGuid(ITenantScoped scope, string table)
    {
        _ = table;
        return Named(scope);
    }

    internal static int? CurrentInt32(ITenantScoped scope, string table) =>
        Named(scope) is { } tenant ? Int32(tenant, table) : null;

    internal static long? CurrentInt64(ITenantScoped scope, string table) =>
        Named(scope) is { } tenant ? Int64(tenant, table) : null;

    // The table is unused here too, as in CurrentGuid.
    internal static string? CurrentText(ITenantScoped scope, string table)
    {
        _ = table;
        return Named(scope) is { } tenant ? TextOf(tenant) : null;
    }

    /// <summary>
    ///     The text a tenant keyed by a <see cref="string" /> is kept as: its <see cref="Guid" /> in the lower-case "D" form,
    ///     which is what a <c>Guid?</c> column with <c>HasConversion&lt;string&gt;()</c> stored before.
    /// </summary>
    /// <remarks>
    ///     The filter compares this text with the column as it is, so a row whose text has another casing (an upper-case
    ///     Guid written by another tool) is NOT read on SQLite and PostgreSQL, which compare text case-sensitively, and
    ///     is on SQL Server under its default case-insensitive collation. Hidden rather than guessed: lower-case such rows
    ///     once (<c>UPDATE t SET TenantId = LOWER(TenantId)</c>).
    /// </remarks>
    internal static string TextOf(Guid tenant) => tenant.ToString("D", CultureInfo.InvariantCulture);

    /// <summary>
    ///     Whether a stored <c>TenantId</c> is <paramref name="inFlight" />, the tenant's value in the column's type: equal,
    ///     or — in a column keeping the Guid's text — the same <see cref="Guid" /> in another casing, which SQL Server's
    ///     case-insensitive collation reads as the tenant's row, so a save in that tenant is not refused.
    /// </summary>
    internal static bool Same(object? stored, object inFlight) =>
        Equals(stored, inFlight) ||
        (stored is string text && inFlight is string expected && Text(text) is { } tenant && tenant == Text(expected));

    // A stored text tenant as the Guid it names, or null for text that names none.
    private static Guid? Text(string text) => Guid.TryParse(text, out var tenant) ? tenant : null;

    // Null for "nobody" as well as for "unrestricted". The first is what makes a read with no resolved tenant
    // empty: the filter then asks for `TenantId IS NOT NULL AND TenantId IS NULL`, which no row satisfies.
    internal static Guid? Named(ITenantScoped scope) =>
        scope.CurrentTenant is { } tenant && tenant != TenantInFlight.Nobody ? tenant : null;

    private static (Expression Stored, Expression Current) ReadersFor(
        Type column, ParameterExpression entity, Expression scope, Expression table)
    {
        var name = Expression.Constant(Columns.TenantId);
        if (TypedFor(column) is { } typed)
        {
            return (Expression.Call(typed.Stored, entity, name), typed.Current(scope, table));
        }

        var (stored, current) = PlainReadersFor(column);
        return (Expression.Call(stored, entity, name), Expression.Call(current, scope, table));
    }

    private static (MethodInfo Stored, MethodInfo Current) PlainReadersFor(Type column)
    {
        if (column == typeof(int?))
        {
            return (StoredInt32, Int32Reader);
        }

        if (column == typeof(string))
        {
            return (StoredText, TextReader);
        }

        return column == typeof(long?) ? (StoredInt64, Int64Reader) : (StoredGuid, GuidReader);
    }

    internal static int Int32(Guid tenant, string table) =>
        TenantNumber.TryRead(tenant, out var number) && number is >= int.MinValue and <= int.MaxValue
            ? (int)number
            : throw NotANumber(tenant, table, "an int");

    internal static long Int64(Guid tenant, string table) =>
        TenantNumber.TryRead(tenant, out var number) ? number : throw NotANumber(tenant, table, "a long");

    private static InvalidOperationException NotANumber(Guid tenant, string table, string kind) =>
        new($"The tenant in flight is {tenant}, and '{table}' keeps its tenant as {kind}, which that is not. " +
            $"Say which tenant by its number — {TenantInFlight.Named}.Use(42), or a number returned to services.AddRaskTenant(sp => …) — " +
            "wherever this table is read or written.");

    private static Type Supported(Type? declared, Type entity)
    {
        var column = declared ?? ShadowColumnFor(entity);

        if (declared is not null && ConventionRegistry.TenantKeyFor(entity) is { } key &&
            (Nullable.GetUnderlyingType(declared) ?? declared) != key)
        {
            throw new InvalidOperationException(
                $"'{entity.Name}' belongs to a tenant keyed by {key.Name} but declares a TenantId of type '{Display(declared)}'. " +
                "Make them agree: drop the TenantId and declare `public BelongsTo<Tenant> Tenant { get; }`, which keeps the " +
                "tenant's own key.");
        }

        return column == typeof(Guid?) || column == typeof(int?) || column == typeof(long?) || column == typeof(string) || TypedFor(column)?.Column == column
            ? column
            : throw new InvalidOperationException(
                $"'{entity.Name}' belongs to a tenant and declares a TenantId of type '{Display(column)}'. " +
                "A tenant-scoped table keeps its tenant in its tenant's key — a Guid, an int, a long, a string or the " +
                "tenant's own typed id. Drop the TenantId and declare `public BelongsTo<Tenant> Tenant { get; }`, which " +
                "gives the column the tenant's key.");
    }

    // The column a Tenant reference keeps: the tenant's key, nullable — a Guid?, a number, the text of a string tenant.
    private static Type ShadowColumnFor(Type entity) =>
        ConventionRegistry.TenantKeyFor(entity) switch
        {
            { } key when key == typeof(int) => typeof(int?),
            { } key when key == typeof(long) => typeof(long?),
            { } key when key == typeof(string) => typeof(string),
            { } key when TypedFor(key) is { } typed => typed.Column,
            _ => typeof(Guid?),
        };

    private static string Display(Type type) =>
        Nullable.GetUnderlyingType(type) is { } underlying ? underlying.Name + "?" : type.Name;

    private static MethodInfo Call(LambdaExpression lambda) => ((MethodCallExpression)lambda.Body).Method;

}
