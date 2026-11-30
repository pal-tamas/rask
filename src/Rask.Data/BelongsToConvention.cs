using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace Rask.Data;

/// <summary>
///     Settles each <see cref="BelongsTo{TAggregate}" /> as the model is finalized: what the configuration wrote over the
///     reference after <c>ApplyRaskConventions</c> mapped its column moves onto it, and a model whose references were never
///     mapped is refused with the line that maps them, rather than EF Core's "could not be mapped".
/// </summary>
internal sealed class BelongsToConvention : IModelFinalizingConvention
{
    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context) =>
        BelongsToRelationships.Settle((IMutableModel)modelBuilder.Metadata);
}
