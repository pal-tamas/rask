using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     What an aggregate's <c>Configure</c> says of a <see cref="ReferencesMany{TTarget}" />: another table or column than
///     the defaults — <c>b.ReferencesMany(r =&gt; r.Cards).ToTable("ReportCardFilters")</c> — and rows it starts with —
///     <c>b.Seed(1, t =&gt; t.Modules, new ModuleId(26), new ModuleId(27))</c>.
/// </summary>
public static class ReferencesManyBuilderExtensions
{
    /// <summary>The table of the set <paramref name="set" />, to name it otherwise than <c>{Owner}{Property}</c>.</summary>
    /// <typeparam name="TOwner">The aggregate declaring the set.</typeparam>
    /// <typeparam name="TTarget">The aggregate the set refers to.</typeparam>
    /// <param name="builder">The aggregate's builder.</param>
    /// <param name="set">The set: <c>r =&gt; r.Cards</c>.</param>
    /// <returns>The set's table.</returns>
    /// <exception cref="InvalidOperationException">The property is no set Rask has mapped in this model.</exception>
    public static ReferencesManyBuilder ReferencesMany<TOwner, TTarget>(
        this EntityTypeBuilder<TOwner> builder, Expression<Func<TOwner, ReferencesMany<TTarget>>> set)
        where TOwner : class
        where TTarget : class, IEntity
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(set);
        var (declaration, row) = ReferencesManyRelationships.RowOf(builder.Metadata, NameOf(set));
        return new ReferencesManyBuilder(declaration, row);
    }

    /// <summary>
    ///     The rows the set <paramref name="set" /> of the owner <paramref name="ownerId" /> starts with, as <c>HasData</c>
    ///     on its table: <c>b.Seed(1, t =&gt; t.Modules, new ModuleId(26), new ModuleId(27))</c>. The same data a
    ///     hand-written link child's <c>HasData(new { TenantId = 1, ModuleId = … })</c> was, so the move is no migration.
    /// </summary>
    /// <typeparam name="TOwner">The aggregate declaring the set.</typeparam>
    /// <typeparam name="TTarget">The aggregate the set refers to.</typeparam>
    /// <typeparam name="TId">The target's id type: <c>ModuleId</c>, or its key's own type.</typeparam>
    /// <param name="builder">The aggregate's builder.</param>
    /// <param name="ownerId">The owner's id, seeded in its own <c>HasData</c>.</param>
    /// <param name="set">The set: <c>t =&gt; t.Modules</c>.</param>
    /// <param name="targets">The ids it holds.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="InvalidOperationException">The property is no set Rask has mapped in this model.</exception>
    public static EntityTypeBuilder<TOwner> Seed<TOwner, TTarget, TId>(
        this EntityTypeBuilder<TOwner> builder, object ownerId, Expression<Func<TOwner, ReferencesMany<TTarget>>> set,
        params TId[] targets)
        where TOwner : class
        where TTarget : class, IEntity
        where TId : notnull
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(ownerId);
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(targets);

        var (declaration, row) = ReferencesManyRelationships.RowOf(builder.Metadata, NameOf(set));
        var seeds = new List<object>(targets.Length);
        foreach (var target in targets)
        {
            var seed = (ReferenceRow<TTarget>)(Activator.CreateInstance(declaration.Row)
                                               ?? throw new InvalidOperationException($"'{declaration.Row.Name}' could not be made."));
            seed.Owner = ownerId;
            seed.Target = ReferencesKeys.AsStored(target)
                          ?? throw new ArgumentException($"A seed of '{declaration.Owner.Name}.{declaration.Property}' names no row.", nameof(targets));
            seeds.Add(seed);
        }

        row.AddData(seeds);
        return builder;
    }

    private static string NameOf(LambdaExpression set) =>
        set.Body is MemberExpression { Member: var member } ? member.Name
        : throw new ArgumentException("Name the set itself: r => r.Cards.", nameof(set));
}
