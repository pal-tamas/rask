using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     Adds <see cref="SqliteGuidTextConvention" /> to every Rask context's model — a <c>RaskDbContext</c>, a read face,
///     and a plain <c>DbContext</c> on <c>UseRaskSqlite</c> holding a battery's tables — ahead of the conventions the
///     context's own <c>ConfigureConventions</c> adds.
/// </summary>
/// <param name="provider">The context's database provider: the convention marks nothing anywhere but SQLite.</param>
internal sealed class SqliteGuidTextConventionSetPlugin(IDatabaseProvider provider) : IConventionSetPlugin
{
    public ConventionSet ModifyConventions(ConventionSet conventionSet)
    {
        conventionSet.Add(new SqliteGuidTextConvention(string.Equals(provider.Name, ProviderNames.Sqlite, StringComparison.Ordinal)));
        return conventionSet;
    }
}
