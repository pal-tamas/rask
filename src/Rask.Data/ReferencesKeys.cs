using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The <see cref="References{TTarget}" /> declarations generated code made, by the entity holding them — and the
///     column values EF Core reads and writes through an entity's indexer, by the column's name.
/// </summary>
internal static class ReferencesKeys
{
    private static readonly ConcurrentDictionary<Type, ConcurrentQueue<ReferencesDeclaration>> Declared = new();

    // Each entity type's declarations by column name, its bases' included: what the indexer looks up on every read.
    private static readonly ConcurrentDictionary<Type, Dictionary<string, ReferencesDeclaration>> ByKey = new();

    /// <summary>Records one declaration.</summary>
    public static void Declare(ReferencesDeclaration declaration)
    {
        Declared.GetOrAdd(declaration.Entity, static _ => new ConcurrentQueue<ReferencesDeclaration>()).Enqueue(declaration);
        ByKey.Clear();
    }

    /// <summary>The declarations <paramref name="entity" /> makes itself, its bases' left out.</summary>
    public static IEnumerable<ReferencesDeclaration> DeclaredBy(Type entity) =>
        Declared.TryGetValue(entity, out var declarations) ? declarations : [];

    /// <summary>Whether any declaration was made at all: a model without one needs no look.</summary>
    public static bool Any => !Declared.IsEmpty;

    /// <summary>The declaration of the reference <paramref name="property" /> on <paramref name="entity" /> or a base.</summary>
    public static ReferencesDeclaration? Find(Type entity, string property)
    {
        for (var type = entity; type is not null; type = type.BaseType)
        {
            if (DeclaredBy(type).FirstOrDefault(d => string.Equals(d.Property, property, StringComparison.Ordinal)) is { } declaration)
            {
                return declaration;
            }
        }

        return null;
    }

    /// <summary>
    ///     Whether <paramref name="key" /> is the relationship a <c>References</c> stands for: a reference across the border,
    ///     never the key a child is held to its parent by, whatever row it names.
    /// </summary>
    public static bool IsReference(IReadOnlyForeignKey key) =>
        Any && key.Properties is [var only] &&
        ByKey.GetOrAdd(key.DeclaringEntityType.ClrType, static type => Columns(type)).ContainsKey(only.Name);

    /// <summary>Whether <paramref name="key" /> is the column of a reference <paramref name="entity" /> or a base declares.</summary>
    public static bool IsColumn(Type entity, string key) =>
        Any && ByKey.GetOrAdd(entity, static type => Columns(type)).ContainsKey(key);

    /// <summary><paramref name="value" /> as its column holds it: a reference's id, anything else as it is.</summary>
    public static object? AsStored(object? value) => value is IHeldReference reference ? reference.Key : value;

    /// <summary>The value of the column <paramref name="key" />: the id the entity's reference holds.</summary>
    public static object? Read(object entity, string key) => Column(entity, key).Read(entity);

    /// <summary>Writes the column <paramref name="key" />'s value into the entity's reference.</summary>
    public static void Write(object entity, string key, object? value) => Column(entity, key).Write(entity, value);

    private static ReferencesDeclaration Column(object entity, string key) =>
        ByKey.GetOrAdd(entity.GetType(), static type => Columns(type)).TryGetValue(key, out var declaration)
            ? declaration
            : throw new InvalidOperationException(
                $"'{entity.GetType().Name}' has no References whose column is '{key}': nothing but a References is read through an entity's indexer.");

    private static Dictionary<string, ReferencesDeclaration> Columns(Type entity)
    {
        var columns = new Dictionary<string, ReferencesDeclaration>(StringComparer.Ordinal);
        for (var type = entity; type is not null; type = type.BaseType)
        {
            foreach (var declaration in DeclaredBy(type))
            {
                columns.TryAdd(declaration.KeyName, declaration);
            }
        }

        return columns;
    }
}
