using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <summary>The app-wide model rules an <see cref="IRaskModel" /> states in its <c>Conventions</c>.</summary>
public static class ModelConfigurationBuilderExtensions
{
    /// <summary>
    ///     Names every primary key, foreign key, unique constraint, index, check and (on SQL Server) default the model did
    ///     not name explicitly, in place of Rask's <c>pk_</c>/<c>fk_</c>/<c>uq_</c>/<c>ix_</c>/<c>ck_</c>/<c>df_</c> names:
    ///     <c>c.ConstraintNames(n =&gt; $"{n.Table}_{n.Joined}_idx")</c>.
    /// </summary>
    /// <param name="configurationBuilder">The conventions being configured.</param>
    /// <param name="name">
    ///     The name for one constraint — <c>n.Prefixed</c> is Rask's — or null to keep EF Core's. A name longer than the
    ///     provider allows is cut to its limit and ends in a hash of the whole name.
    /// </param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     Applied as the model is finalized, after every entity's own <c>Configure</c>: a <c>HasDatabaseName</c> or
    ///     <c>HasConstraintName</c> there wins. In a Rask context it names the constraints after every other convention,
    ///     wherever in <c>Conventions</c> it is called.
    /// </remarks>
    public static ModelConfigurationBuilder ConstraintNames(
        this ModelConfigurationBuilder configurationBuilder, Func<Constraint, string?> name)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        ArgumentNullException.ThrowIfNull(name);

        var naming = StoreNameConvention.For(configurationBuilder);
        naming.Constraints = name;
        if (!naming.NamesConstraintsLast)
        {
            naming.NameConstraints(configurationBuilder);
        }

        return configurationBuilder;
    }

    /// <summary>
    ///     What a delete does, for every relationship the model left to convention: <paramref name="children" /> for an
    ///     aggregate's children, <paramref name="others" /> for every other foreign key.
    /// </summary>
    /// <param name="configurationBuilder">The conventions being configured.</param>
    /// <param name="children">For a child's key to its aggregate — Rask's own rule is <see cref="Microsoft.EntityFrameworkCore.DeleteBehavior.Cascade" />.</param>
    /// <param name="others">For every other foreign key.</param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     <see cref="Microsoft.EntityFrameworkCore.DeleteBehavior.ClientCascade" /> keeps the children going with their
    ///     aggregate while the database's own key says <c>NO ACTION</c> — what a schema another tool made usually has.
    ///     An <c>OnDelete</c> in an entity's own <c>Configure</c> wins.
    /// </remarks>
    public static ModelConfigurationBuilder DeleteBehavior(
        this ModelConfigurationBuilder configurationBuilder, DeleteBehavior children, DeleteBehavior others)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        configurationBuilder.Conventions.Add(_ => new DeleteBehaviorConvention(children, others));
        return configurationBuilder;
    }

    /// <summary>
    ///     What a delete does, for every foreign key the model left to convention that is no aggregate's child's:
    ///     <c>c.DeleteBehavior(others: DeleteBehavior.Restrict)</c> — a schema whose every reference has always said
    ///     <c>RESTRICT</c> keeps saying it with no <c>Reference(x =&gt; x.Y).OnDelete(DeleteBehavior.Restrict)</c> per entity.
    /// </summary>
    /// <param name="configurationBuilder">The conventions being configured.</param>
    /// <param name="others">For every foreign key but a child's to its aggregate, which keeps Rask's own rule.</param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     Without it a <c>References</c> refuses the delete of the row it names as <c>NoAction</c>; <c>Restrict</c> refuses it
    ///     the same way, with the same sentence. An <c>OnDelete</c> in an entity's own <c>Configure</c> wins.
    /// </remarks>
    public static ModelConfigurationBuilder DeleteBehavior(this ModelConfigurationBuilder configurationBuilder, DeleteBehavior others)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);

        configurationBuilder.Conventions.Add(_ => new DeleteBehaviorConvention(children: null, others));
        return configurationBuilder;
    }
}
