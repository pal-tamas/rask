using System.Buffers;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

/// <summary>
///     The tables of a model the tenant filter narrows, as its database writes their names, and the check a query's
///     command has to pass before it runs: the read guard's second half, which covers what a row check cannot see.
/// </summary>
/// <remarks>
///     <para>
///         A projection — <c>Select(f =&gt; new { f.Litres })</c> — materializes no entity, so its rows carry no
///         <c>TenantId</c> to compare. Its SQL does: a query that reads a tenant table must name the tenant in flight,
///         as a parameter the filter bound or as the literal a provider may inline. A command that reads one and names
///         another tenant, or none, is stopped before it reaches the database.
///     </para>
///     <para>
///         What this cannot tell: a tenant kept as a NUMBER is matched against every number the command carries, so a
///         query whose filter lost its tenant still passes when another parameter happens to hold the same number (a
///         page size of 1 in tenant 1). A Guid tenant is never matched by chance.
///     </para>
/// </remarks>
internal sealed class TenantTables
{
    private const string Annotation = "Rask:TenantTables";

    private readonly string[] _names;
    private readonly SearchValues<string>? _search;

    // How the tenant columns hand a Guid tenant to the database, when not as it is: SQL Server's time-ordered layout, text.
    private readonly ValueConverter[] _stored;

    private TenantTables(DbContext context)
    {
        var sql = context.GetService<ISqlGenerationHelper>();

        // A table as a query reads it: after FROM or JOIN, and named by an alias — ` "fuelings" AS "f"`. A column of the
        // same name is written after its alias and a dot ("f"."fuelings"), so it is never taken for the table.
        _names =
        [
            .. context.Model.GetEntityTypes()
                .Where(Watches)
                .SelectMany(static type => new[] { (Name: type.GetTableName(), Schema: type.GetSchema()), (Name: type.GetViewName(), Schema: type.GetViewSchema()) })
                .Where(static table => table.Name is not null)
                .Select(table => " " + sql.DelimitIdentifier(table.Name!, table.Schema) + " AS ")
                .Distinct(StringComparer.Ordinal),
        ];
        _search = _names.Length == 0 ? null : SearchValues.Create(_names, StringComparison.Ordinal);
        _stored =
        [
            .. context.Model.GetEntityTypes()
                .Where(Watches)
                .Select(static type => type.FindProperty(Columns.TenantId)?.GetTypeMapping().Converter)
                .OfType<ValueConverter>()
                .Where(static converter => (Nullable.GetUnderlyingType(converter.ModelClrType) ?? converter.ModelClrType) == typeof(Guid))
                .Distinct(),
        ];
    }

    /// <summary>
    ///     Whether the guard watches the rows of <paramref name="type" />: its root is narrowed by the tenant filter, or is
    ///     the app's user of a tenant (<see cref="AccountTenancy" />) — watched by what it is, not only by the filter it
    ///     carries, so an account table whose filter went missing fails closed instead of reading every tenant's accounts.
    /// </summary>
    /// <param name="type">An entity type of a model.</param>
    internal static bool Watches(IReadOnlyEntityType type)
    {
        var root = type.GetRootType();
        return root.FindDeclaredQueryFilter(ModelBuilderExtensions.TenantFilter) is not null
               || (AccountTenancy.Is(root.ClrType) && root.FindProperty(Columns.TenantId) is not null);
    }

    /// <summary>The tenant tables of <paramref name="context" />'s model, worked out once and kept on it.</summary>
    internal static TenantTables Of(DbContext context) =>
        context.Model.GetOrAddRuntimeAnnotationValue(Annotation, static owner => new TenantTables(owner!), context);

    /// <summary>The first tenant table <paramref name="sql" /> reads, as written there, or null for none.</summary>
    internal string? ReadBy(string sql)
    {
        var at = _search is null ? -1 : sql.AsSpan().IndexOfAny(_search);
        return at < 0 ? null : Array.Find(_names, name => sql.AsSpan(at).StartsWith(name, StringComparison.Ordinal))?.Trim()[..^3];
    }

    /// <summary>
    ///     Whether <paramref name="command" /> names <paramref name="tenant" />: a parameter holding it, in any type a tenant
    ///     is bound as — a <see cref="Guid" />, its text, its bytes, the number it carries — or its literal in the SQL.
    /// </summary>
    internal static bool Names(DbCommand command, Guid tenant) => Names(command, tenant, []);

    /// <summary><see cref="Names(DbCommand, Guid)" />, the tenant also as this model's tenant columns store it.</summary>
    internal bool NamesStored(DbCommand command, Guid tenant) =>
        Names(command, tenant, _stored.Length == 0 ? [] : [.. _stored.Select(converter => converter.ConvertToProvider(tenant))]);

    private static bool Names(DbCommand command, Guid tenant, object?[] stored)
    {
        foreach (DbParameter parameter in command.Parameters)
        {
            if (Holds(parameter.Value, tenant) || Array.Exists(stored, value => Same(parameter.Value, value)))
            {
                return true;
            }
        }

        if (Array.Exists(stored, value => value is Guid guid && command.CommandText.Contains(guid.ToString("D"), StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return command.CommandText.Contains(tenant.ToString("D"), StringComparison.OrdinalIgnoreCase)
               || (TenantNumber.TryRead(tenant, out var number) && ContainsNumber(command.CommandText, number));
    }

    private static bool Same(object? bound, object? stored) => (bound, stored) switch
    {
        (byte[] left, byte[] right) => left.AsSpan().SequenceEqual(right),
        (string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase),
        _ => bound is not null && bound.Equals(stored),
    };

    private static bool Holds(object? value, Guid tenant) => value switch
    {
        Guid guid => guid == tenant,
        string text => Guid.TryParse(text, out var guid) && guid == tenant,
        int number => TenantNumber.ToGuid(number) == tenant,
        long number => TenantNumber.ToGuid(number) == tenant,
        byte[] { Length: 16 } bytes => new Guid(bytes) == tenant,
        _ => false,
    };

    // Where a literal may start or end: not inside a longer number or a name.
    private static bool Edge(char next) => !char.IsLetterOrDigit(next) && next != '_';

    // The number as a literal of its own, not inside a longer one, a name or a parameter.
    private static bool ContainsNumber(string sql, long number)
    {
        var literal = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        for (var at = sql.IndexOf(literal, StringComparison.Ordinal); at >= 0; at = sql.IndexOf(literal, at + 1, StringComparison.Ordinal))
        {
            var before = at == 0 ? ' ' : sql[at - 1];
            var after = at + literal.Length >= sql.Length ? ' ' : sql[at + literal.Length];
            if (Edge(before) && before is not ('@' or '$' or ':') && Edge(after))
            {
                return true;
            }
        }

        return false;
    }
}
