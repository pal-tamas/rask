using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <summary>
///     Builds a context's relational model (its tables and columns) while EF Core builds the model, instead of on the
///     first save or query that asks for it.
/// </summary>
/// <remarks>
///     <para>
///         EF Core 11.0.0 leaves it to a factory the first <c>GetRelationalModel</c> runs, and that call races: a thread
///         that finds no relational model yet, and then no factory either — because another thread has just built the
///         model and removed the factory — throws "The model must be finalized and its runtime dependencies must be
///         initialized before 'GetRelationalModel' can be used." from inside <c>SaveChanges</c> or a query. Fixed upstream
///         (dotnet/efcore#39216) after 11.0.0; until a release carries it, the model is built here, by the one thread that
///         builds the model under EF Core's own lock, before any context is handed it.
///     </para>
///     <para>
///         The convention runs after EF Core's <c>RuntimeModelConvention</c> (a plugin's conventions are added after the
///         provider's), so it is handed the runtime model the contexts use. Compiled into <c>Rask.SqlServer</c> as well.
///     </para>
/// </remarks>
internal sealed class RelationalModelUpFront : IModelFinalizedConvention, IConventionSetPlugin
{
    public IModel ProcessModelFinalized(IModel model)
    {
        if (model.FindRuntimeAnnotation(RelationalAnnotationNames.RelationalModelFactory) is not null)
        {
            _ = model.GetRelationalModel();
        }

        return model;
    }

    public ConventionSet ModifyConventions(ConventionSet conventionSet)
    {
        conventionSet.Add(this);
        return conventionSet;
    }

    /// <summary>Registers the convention in EF Core's internal services, once however many extensions ask.</summary>
    /// <param name="services">EF Core's internal service collection.</param>
    internal static void Register(IServiceCollection services) =>
        new EntityFrameworkServicesBuilder(services).TryAdd<IConventionSetPlugin, RelationalModelUpFront>();
}
