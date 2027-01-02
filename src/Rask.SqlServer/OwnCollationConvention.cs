using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace Rask.SqlServer;

/// <summary>
///     Marks each property the model gave a collation of its own, so the query SQL writer can leave its <c>ORDER BY</c> as
///     the model said (<see cref="RaskSqlServerQuerySqlGenerator" />).
/// </summary>
/// <remarks>
///     The collation itself is a design-time annotation, which the model a query runs by does not keep; this mark is
///     Rask's own, and is kept.
/// </remarks>
internal sealed class OwnCollationConvention : IModelFinalizingConvention
{
    /// <summary>The mark: a property whose column the model named a collation for.</summary>
    internal const string Annotation = "Rask:OwnCollation";

    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var property in modelBuilder.Metadata.GetEntityTypes()
                     .SelectMany(static e => e.GetDeclaredProperties())
                     .Where(static p => p.GetCollation() is not null))
        {
            property.Builder.HasAnnotation(Annotation, true);
        }
    }
}
