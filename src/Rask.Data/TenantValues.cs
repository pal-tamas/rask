using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Rask.Data;

/// <summary>
///     The <see cref="BelongsToTenant{TAggregate}" /> declarations generated code made, by the shared aggregate holding them,
///     and what each aggregate's values were when they were read or last saved: what a save compares them with.
/// </summary>
internal static class TenantValues
{
    private static readonly ConcurrentDictionary<Type, ConcurrentQueue<TenantValueDeclaration>> Declared = new();

    // The values each aggregate held for the tenant in flight when it was read or last saved, by the reference's name.
    private static readonly ConditionalWeakTable<object, Dictionary<string, object?>> AsRead = [];

    /// <summary>Whether any declaration was made at all: a model without one needs no look.</summary>
    public static bool Any => !Declared.IsEmpty;

    /// <summary>Records one declaration.</summary>
    public static void Declare(TenantValueDeclaration declaration) =>
        Declared.GetOrAdd(declaration.Entity, static _ => new ConcurrentQueue<TenantValueDeclaration>()).Enqueue(declaration);

    /// <summary>The declarations of <paramref name="entity" />, its bases' included.</summary>
    public static IReadOnlyList<TenantValueDeclaration> Of(Type entity)
    {
        if (Declared.IsEmpty)
        {
            return [];
        }

        var all = new List<TenantValueDeclaration>();
        for (var type = entity; type is not null; type = type.BaseType)
        {
            if (Declared.TryGetValue(type, out var declarations))
            {
                all.AddRange(declarations.Where(d => !all.Exists(a => string.Equals(a.Property, d.Property, StringComparison.Ordinal))));
            }
        }

        return all;
    }

    /// <summary>The declaration of <paramref name="property" /> on <paramref name="entity" /> or a base, or null.</summary>
    public static TenantValueDeclaration? Find(Type entity, string property) =>
        Of(entity).FirstOrDefault(d => string.Equals(d.Property, property, StringComparison.Ordinal));

    /// <summary>Remembers what <paramref name="entity" /> holds now as what it was read with.</summary>
    public static void Remember(object entity)
    {
        var declarations = Of(entity.GetType());
        if (declarations.Count == 0)
        {
            return;
        }

        AsRead.AddOrUpdate(entity, declarations.ToDictionary(static d => d.Property, d => d.Read(entity), StringComparer.Ordinal));
    }

    /// <summary>Whether <paramref name="entity" />'s values were read or saved already.</summary>
    public static bool IsRead(object entity) => AsRead.TryGetValue(entity, out _);

    /// <summary>
    ///     The declarations whose value <paramref name="entry" />'s save changes: every one set on a new row, every one that
    ///     differs from what was read on a stored one. None for a row being deleted.
    /// </summary>
    public static List<TenantValueDeclaration> Changed(EntityEntry entry)
    {
        if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Unchanged))
        {
            return [];
        }

        var declarations = Of(entry.Metadata.ClrType);
        if (declarations.Count == 0)
        {
            return [];
        }

        var entity = entry.Entity;
        AsRead.TryGetValue(entity, out var read);
        return [.. declarations.Where(d => !Equals(d.Read(entity), read?.GetValueOrDefault(d.Property)))];
    }

    /// <summary>The names of the references <paramref name="entry" />'s save changes, for its IsChanged and its event.</summary>
    public static IEnumerable<string> ChangedMembers(EntityEntry entry) =>
        entry.State is EntityState.Modified or EntityState.Unchanged ? Changed(entry).Select(static d => d.Property) : [];
}
