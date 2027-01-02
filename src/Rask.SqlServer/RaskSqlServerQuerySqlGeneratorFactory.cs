// EF1001: ISqlServerSingletonOptions is the provider's own options service, in its Internal namespace, which the SQL
// writer it derives from takes.
#pragma warning disable EF1001

using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.SqlServer.Infrastructure.Internal;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.SqlServer;

/// <summary>
///     Makes the SQL writer of a <c>UseRaskSqlServer</c> context whose database orders text otherwise than the app's
///     language: <see cref="RaskSqlServerQuerySqlGenerator" />. Registered in place of the provider's only then.
/// </summary>
/// <param name="dependencies">The provider's.</param>
/// <param name="typeMappingSource">The provider's.</param>
/// <param name="sqlServerSingletonOptions">The provider's.</param>
/// <param name="textOrder">The app's language's order, as the context's options carry it.</param>
internal sealed class RaskSqlServerQuerySqlGeneratorFactory(
    QuerySqlGeneratorDependencies dependencies,
    IRelationalTypeMappingSource typeMappingSource,
    ISqlServerSingletonOptions sqlServerSingletonOptions,
    SqlServerTextOrder textOrder) : IQuerySqlGeneratorFactory
{
    public QuerySqlGenerator Create() =>
        new RaskSqlServerQuerySqlGenerator(dependencies, typeMappingSource, sqlServerSingletonOptions, textOrder.Collation);
}
