using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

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

    public static IEnumerable<ReferencesManyDeclaration> DeclaredBy(Type owner) =>
        ByOwner.TryGetValue(owner, out var declarations) ? declarations : [];

    /// <summary>The owner of a set's row type, whose tenancy the row has; null for any other type.</summary>
    public static Type? OwnerOf(Type row) => Any ? Find(row)?.Owner : null;

    /// <summary>The row entity type of <paramref name="declaration" /> in <paramref name="model" />, or null.</summary>
    public static IMutableEntityType? RowOf(IMutableModel model, ReferencesManyDeclaration declaration) =>
        model.FindEntityType(declaration.Row);

    /// <summary>The delete a row's key to its target takes: the hand-written link child's, which refuses it.</summary>
    public const DeleteBehavior TargetDelete = DeleteBehavior.Restrict;
}
