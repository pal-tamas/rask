using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace Rask.Data;

/// <summary>
///     Moves each <c>b.Prune(…)</c> off the model a migration is made from and onto the built one, as a runtime annotation:
///     a declaration holds a predicate and a schedule, which no snapshot can write, and only the running app reads it.
/// </summary>
/// <remarks>
///     A runtime annotation can only be set once the model is read-only, so the declarations are taken off while it is
///     finalized and put back on when it is. One instance per model build, so what it holds is that model's alone.
/// </remarks>
internal sealed class PruneConvention : IModelFinalizingConvention, IModelFinalizedConvention
{
    private readonly Dictionary<string, object> _declared = new(StringComparer.Ordinal);

    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            if (entityType.FindAnnotation(BulkPrune.DeclaredAnnotation)?.Value is { } declared)
            {
                _declared[entityType.Name] = declared;
                entityType.RemoveAnnotation(BulkPrune.DeclaredAnnotation);
            }
        }
    }

    public IModel ProcessModelFinalized(IModel model)
    {
        foreach (var (name, declared) in _declared)
        {
            if (model.FindEntityType(name) is { } entityType)
            {
                entityType.SetRuntimeAnnotation(BulkPrune.Annotation, declared);
            }
        }

        return model;
    }
}
