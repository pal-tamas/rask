using System.ComponentModel;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     The unique index of each property holding a value object that says <c>Unique&lt;…&gt;</c>, and of each entity that
///     says it of itself: the generated model declares it, and it is made once every relationship and the tenant column are
///     in the model, over what the type arguments name. Called by generated code.
/// </summary>
/// <remarks>
///     <para>
///         The key is the value's columns — one, or each member of a value object of several, in the order it declares
///         them — then each part the type arguments name, in the order they are written: the tenant column
///         (<c>Unique&lt;Tenant&gt;</c>), an aggregate the row names — the parent a child is held by, or a reference. An
///         entity that says <c>Unique&lt;…&gt;</c> of itself has no value: its key is those parts alone, one row per what
///         they name. A condition (<c>UniqueWhen&lt;T&gt;.When</c>) becomes the index's filter, written for the provider as
///         <c>HasIndex(…).Where(…)</c> writes one.
///     </para>
///     <para>
///         An aggregate written twice (<c>Unique&lt;Fueling, Fueling, SupplyPart&gt;</c>) takes the row's references to it
///         in the order the row declares them.
///     </para>
///     <para>
///         The index carries the display name of what it is over, which the refusal says its sentence of, and the fields it
///         is shown under: the value and each reference — never the tenant, nor a child's parent, which no form edits.
///     </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class UniqueIndexes
{
    private const string Annotation = "Rask:UniqueDeclared";

    /// <summary>Declares the unique index of <paramref name="property" />, or of the row itself.</summary>
    /// <param name="entity">The entity's builder.</param>
    /// <param name="property">The property holding the unique value; null for an entity unique by what it names alone.</param>
    /// <param name="display">Its display name — <c>[Display(Name = "Név")]</c> — or null for its name in words.</param>
    /// <param name="members">The members of a value object of several, in the order it declares them; empty for a value of one column.</param>
    /// <param name="within">
    ///     The rest of the key, in the order written: <c>typeof(ITenant)</c> for the tenant column, an aggregate the row names
    ///     for its key — a child's parent, a reference.
    /// </param>
    /// <param name="rows">The rows the index holds, or null for every row.</param>
    /// <param name="condition">What declares <paramref name="rows" />, for an error: <c>LiveCompany.When</c>.</param>
    /// <returns>The same builder.</returns>
    public static EntityTypeBuilder Declare(
        EntityTypeBuilder entity, string? property, string? display, string[] members, Type[] within, LambdaExpression? rows, string? condition)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(within);

        var declared = entity.Metadata.FindAnnotation(Annotation)?.Value as List<UniqueDeclaration> ?? [];
        declared.RemoveAll(d => string.Equals(d.Property, property, StringComparison.Ordinal));
        declared.Add(new UniqueDeclaration(property, display ?? (property is null ? null : DisplayNames.Words(property)), members, within, rows, condition));
        entity.Metadata.SetAnnotation(Annotation, declared);
        return entity;
    }

    /// <summary>Makes the declared indexes, and takes the declarations — which no migration snapshot can write — away.</summary>
    internal static void Apply(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
        {
            if (entityType.FindAnnotation(Annotation)?.Value is not List<UniqueDeclaration> declared)
            {
                continue;
            }

            entityType.RemoveAnnotation(Annotation);
            foreach (var unique in declared)
            {
                Make(entityType, unique);
            }
        }
    }

    private static void Make(IMutableEntityType entityType, UniqueDeclaration unique)
    {
        var key = new List<IMutablePropertyBase>();
        var fields = new List<string>();

        if (unique.Property is { } property)
        {
            foreach (var column in ValueColumns(entityType, unique, property))
            {
                key.Add(column);
                fields.Add(unique.Members.Length == 0 ? property : property + "." + column.Name);
            }
        }

        var taken = new Dictionary<Type, int>();
        Type? last = null;
        foreach (var part in unique.Within)
        {
            if (part == typeof(ITenant))
            {
                key.Add(entityType.FindProperty(Columns.TenantId)
                        ?? throw Refused(entityType, unique, "names the tenant, but the row keeps no tenant column: it belongs to no tenant"));
                continue;
            }

            last = part;
            var occurrence = taken.TryGetValue(part, out var seen) ? seen : 0;
            taken[part] = occurrence + 1;
            var (columns, isParent, why) = RowKeys.Of(entityType, part, occurrence, unique.Within.Count(w => w == part));
            if (why is not null)
            {
                throw Refused(entityType, unique, why);
            }

            foreach (var column in columns)
            {
                var named = entityType.FindProperty(column)!;
                key.Add(named);
                if (!isParent)
                {
                    fields.Add(BelongsToRelationships.FieldOf(named));
                }
            }
        }

        var distinct = key.Distinct().ToList();
        if (distinct.Count == 0)
        {
            throw Refused(entityType, unique, "names nothing to be unique within");
        }

        var index = entityType.FindIndex(distinct) ?? entityType.AddIndex(distinct);
        index.IsUnique = true;
        index.SetAnnotation(UniqueViolation.Annotation, unique.Display ?? DisplayNames.Words(fields.LastOrDefault() ?? last?.Name ?? entityType.ClrType.Name));
        index.SetAnnotation(UniqueViolation.FieldAnnotation, string.Join(',', fields.Distinct(StringComparer.Ordinal)));
        if (unique.Rows is { } rows)
        {
            index.SetAnnotation(FilteredIndexConvention.Annotation, new DeclaredExpression(rows, unique.Condition ?? rows.ToString()));
        }
    }

    // The value's columns: the property itself, or each member of the value object it holds, in the order the value declares them.
    private static IEnumerable<IMutablePropertyBase> ValueColumns(IMutableEntityType entityType, UniqueDeclaration unique, string property)
    {
        if (unique.Members.Length == 0)
        {
            return [entityType.FindProperty(property) ?? throw Refused(entityType, unique, "is held by no column of the row")];
        }

        var complex = entityType.FindComplexProperty(property)
                      ?? throw Refused(entityType, unique, "is held by no value object of the row's own columns");
        return unique.Members.Select(member => (IMutablePropertyBase?)complex.ComplexType.FindProperty(member)
                                               ?? throw Refused(entityType, unique, "names the member " + member + ", which is no column of it"));
    }

    private static InvalidOperationException Refused(IReadOnlyEntityType entityType, UniqueDeclaration unique, string why) =>
        new(unique.Property is { } property
            ? $"'{entityType.ClrType.Name}.{property}' is unique within what its type {why}."
            : $"'{entityType.ClrType.Name}' is unique within what it {why}.");

    private sealed record UniqueDeclaration(
        string? Property, string? Display, string[] Members, Type[] Within, LambdaExpression? Rows, string? Condition);
}
