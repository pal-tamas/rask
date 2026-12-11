using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The sentence of a reference declared with <c>WhenMissing(id =&gt; …)</c>: the id the save or the form set, which names
///     no row of the tenant in flight, worded by the app.
/// </summary>
/// <remarks>
///     <para>
///         Nothing is read for it: the id is what the person chose, so saying it back tells nobody anything — the same
///         sentence for a row that is not there and for another tenant's, as the constant one is.
///     </para>
///     <para>
///         The relationship's own sentence answers first — its function, then its string — then the referenced entity's,
///         in the same order, then the strings catalog's <c>ValidationNotFound</c>. A key of several columns, or a sentence
///         that throws, falls through to the next. Kept beside the model, as <see cref="UniqueNaming" /> keeps its own.
///     </para>
/// </remarks>
internal static class MissingNaming
{
    private static readonly ConcurrentDictionary<(Type Dependent, Type Principal, string Columns), IMissingNamer> Relationships = new();
    private static readonly ConcurrentDictionary<Type, IMissingNamer> Entities = new();

    /// <summary>Records that a reference through <paramref name="key" /> that misses is worded by <paramref name="namer" />.</summary>
    internal static void Remember(IReadOnlyForeignKey key, IMissingNamer namer) => Relationships[KeyOf(key)] = namer;

    /// <summary>Records that a reference to <paramref name="principal" /> that misses is worded by <paramref name="namer" />.</summary>
    internal static void Remember(Type principal, IMissingNamer namer) => Entities[principal] = namer;

    /// <summary>The relationship's own sentence about <paramref name="values" />, or null.</summary>
    internal static string? OfRelationship(IReadOnlyForeignKey key, IReadOnlyList<object?> values) =>
        Relationships.IsEmpty ? null : Said(Relationships.GetValueOrDefault(KeyOf(key)), values);

    /// <summary>The referenced entity's sentence about <paramref name="values" />, or null.</summary>
    internal static string? OfEntity(IReadOnlyForeignKey key, IReadOnlyList<object?> values) => OfEntity(key.PrincipalEntityType, values);

    /// <summary>The sentence <paramref name="referenced" /> says about <paramref name="values" /> of its own key, or null.</summary>
    internal static string? OfEntity(IReadOnlyEntityType referenced, IReadOnlyList<object?> values)
    {
        if (Entities.IsEmpty)
        {
            return null;
        }

        for (var principal = referenced; principal is not null; principal = principal.BaseType)
        {
            if (Entities.TryGetValue(principal.ClrType, out var namer))
            {
                return Said(namer, values);
            }
        }

        return null;
    }

    /// <summary>The sentence <paramref name="aggregate" /> (or a type it derives from) says about <paramref name="id" />, or null.</summary>
    internal static string? OfType(Type aggregate, object id)
    {
        if (Entities.IsEmpty)
        {
            return null;
        }

        for (var type = aggregate; type is not null; type = type.BaseType)
        {
            if (Entities.TryGetValue(type, out var namer))
            {
                return Said(namer, [id]);
            }
        }

        return null;
    }

    private static string? Said(IMissingNamer? namer, IReadOnlyList<object?> values)
    {
        if (namer is null || values is not [var id])
        {
            return null;
        }

        try
        {
            return namer.Say(id) is { Length: > 0 } said ? said : null;
        }
        catch (Exception unsaid) when (StoreSentence.Unsaid(unsaid))
        {
            return null;
        }
    }

    private static (Type, Type, string) KeyOf(IReadOnlyForeignKey key) =>
        (key.DeclaringEntityType.ClrType, key.PrincipalEntityType.ClrType, string.Join('+', key.Properties.Select(static p => p.Name)));
}
