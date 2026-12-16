using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     One <see cref="ReferencesMany{TTarget}" /> as its generated code declared it: the owner, the property, the target,
///     the row type Rask generated for it, the two key types and the hidden navigation EF Core maps the rows through.
/// </summary>
internal sealed record ReferencesManyDeclaration(
    [property: DynamicallyAccessedMembers(DataTrimming.Entity)] Type Owner,
    string Property,
    [property: DynamicallyAccessedMembers(DataTrimming.Entity)] Type Target,
    [property: DynamicallyAccessedMembers(DataTrimming.Entity)] Type Row,
    [property: DynamicallyAccessedMembers(DataTrimming.Entity)] Type OwnerKey,
    [property: DynamicallyAccessedMembers(DataTrimming.Entity)] Type TargetKey,
    string Navigation,
    Func<object, IEnumerable<object>> Read)
{
    /// <summary>The owner's column, by default: <c>ReportId</c>.</summary>
    public string OwnerProperty => Owner.Name + ReferencesDeclaration.KeySuffix;

    /// <summary>The target's column, by default: <c>CardId</c>.</summary>
    public string TargetProperty => Target.Name + ReferencesDeclaration.KeySuffix;

    /// <summary>The table, by default: <c>ReportCards</c>.</summary>
    public string Table => Owner.Name + Property;
}

/// <summary>Every <see cref="ReferencesMany{TTarget}" /> the loaded assemblies declared, by owner and by row type.</summary>
internal static class ReferencesManyRows
{
    private static readonly ConcurrentDictionary<Type, ReferencesManyDeclaration> ByRow = new();
    private static readonly ConcurrentDictionary<Type, ConcurrentQueue<ReferencesManyDeclaration>> ByOwner = new();

    public static bool Any => !ByRow.IsEmpty;

    public static void Declare(ReferencesManyDeclaration declaration)
    {
        if (ByRow.TryAdd(declaration.Row, declaration))
        {
            ByOwner.GetOrAdd(declaration.Owner, static _ => new ConcurrentQueue<ReferencesManyDeclaration>()).Enqueue(declaration);
        }
    }

    public static ReferencesManyDeclaration Of(Type row) =>
        Find(row) ?? throw new InvalidOperationException($"'{row.Name}' is no row of a ReferencesMany Rask has declared.");

    public static ReferencesManyDeclaration? Find(Type row) => ByRow.GetValueOrDefault(row);

    public static IEnumerable<ReferencesManyDeclaration> DeclaredBy(Type owner) =>
        ByOwner.TryGetValue(owner, out var declarations) ? declarations : [];

    public static ReferencesManyDeclaration? Find(Type owner, string property)
    {
        for (var type = owner; type is not null; type = type.BaseType)
        {
            if (DeclaredBy(type).FirstOrDefault(d => string.Equals(d.Property, property, StringComparison.Ordinal)) is { } declaration)
            {
                return declaration;
            }
        }

        return null;
    }

    /// <summary>The owner of a set's row type, whose tenancy the row has; null for any other type.</summary>
    public static Type? OwnerOf(Type row) => Any ? Find(row)?.Owner : null;

    /// <summary>The row entity type of <paramref name="declaration" /> in <paramref name="model" />, or null.</summary>
    public static IMutableEntityType? RowOf(IMutableModel model, ReferencesManyDeclaration declaration) =>
        model.FindEntityType(declaration.Row);

    /// <summary>The delete a row's key to its target takes: the hand-written link child's, which refuses it.</summary>
    public const DeleteBehavior TargetDelete = DeleteBehavior.Restrict;
}
