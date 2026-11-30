using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Metadata.Conventions.Infrastructure;
using Rask.Data;

namespace Rask.SQLite;

/// <summary>
///     Adds the conventions that make a <c>UseRaskSqlite</c> column hold its value as a server's would —
///     <see cref="UtcMomentConvention" /> (a moment as its UTC instant), <see cref="MomentOrderConvention" /> and
///     <see cref="DecimalScaleConvention" /> — ahead of EF Core's own.
/// </summary>
internal sealed class SqliteColumnConventionSetPlugin : IConventionSetPlugin
{
    public ConventionSet ModifyConventions(ConventionSet conventionSet)
    {
        // First, so each converter is the property's before EF picks its type mapping, and the moment collation is set
        // before a convention that collates every text column (the app's language's) would read the converted column as text.
        conventionSet.ModelFinalizingConventions.Insert(0, new UtcMomentConvention(rewritesWallClock: true));

        // Last of the entity-added conventions: after [NotMapped] set the stamps aside and discovery took a Timestamp for a
        // navigation, both of which it overrides (TimestampConvention).
        if (!conventionSet.EntityTypeAddedConventions.OfType<TimestampConvention>().Any())
        {
            var timestamps = new TimestampConvention();
            conventionSet.EntityTypeAddedConventions.Add(timestamps);
            conventionSet.ModelFinalizingConventions.Insert(0, timestamps);
        }
        conventionSet.ModelFinalizingConventions.Insert(1, new MomentOrderConvention());
        conventionSet.ModelFinalizingConventions.Insert(2, new DecimalScaleConvention());
        return conventionSet;
    }
}
