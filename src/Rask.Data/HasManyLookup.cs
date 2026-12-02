using System.Diagnostics.CodeAnalysis;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     A child found by its id: <c>order.Lines[lineId]</c> refuses when there is no such line, <c>order.Lines.Find(lineId)</c>
///     asks.
/// </summary>
/// <remarks>
///     <para>
///         C# 15 extension members over <see cref="HasMany{TChild}" />, the id's type read off the child's
///         <see cref="Entity{TId}" />: only the child's own id type compiles. For a child keyed by a typed id
///         (<c>public readonly partial record struct OrderLineId(Guid Value);</c>) <c>Lines[lineId]</c> compiles and
///         <c>Lines[5]</c> and <c>Lines[someGuid]</c> do not. HasMany has no positional indexer, so the indexer is
///         always an id — a child's place is <see cref="HasMany{TChild}.At(int)" />.
///     </para>
///     <para>
///         A missing id is the person's mistake, not the program's — a line someone else removed a moment ago — so the
///         indexer refuses the operation with the sentence a missing reference says ("No such order line.", "Nincs ilyen
///         sor."), naming the child by its <c>[Display(Name = "…")]</c>, else by its type in words.
///     </para>
/// </remarks>
public static class HasManyLookup
{
    extension<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TChild, TId>(HasMany<TChild> children)
        where TChild : Entity<TId>
    {
        /// <summary>The child whose id is <paramref name="id" />, or the operation refused: "No such order line."</summary>
        /// <param name="id">The child's id.</param>
        /// <exception cref="RaskValidationException">No child has <paramref name="id" />.</exception>
        public TChild this[TId id] => children.Find(id) ?? throw new RaskValidationException(MissingSentence.OfChild(typeof(TChild)));

        /// <summary>The child whose id is <paramref name="id" />, or <see langword="null" /> when there is none.</summary>
        /// <param name="id">The child's id.</param>
        /// <returns>The child, or <see langword="null" />.</returns>
        public TChild? Find(TId id)
        {
            ArgumentNullException.ThrowIfNull(children);

            var same = EqualityComparer<TId>.Default;
            foreach (var child in children)
            {
                if (same.Equals(child.Id, id))
                {
                    return child;
                }
            }

            return null;
        }
    }
}
