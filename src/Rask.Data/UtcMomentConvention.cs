using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     Stores every <see cref="Moment" /> value object as the UTC instant it holds, on every provider Rask maps: SQL
///     Server's <c>datetime2</c>, SQLite's text and PostgreSQL's <c>timestamptz</c> (which refuses a wall-clock time
///     outright) — so the same moment is saved, read, compared and ordered alike on every database, the hour the clock
///     shows twice in autumn included.
/// </summary>
/// <remarks>
///     <para>
///         Runs first among the finalizing conventions, before EF Core picks each column's type mapping from its
///         converter. Rask's own converter stores the instant itself (<see cref="OneValueConverters.StoringInstant" />);
///         a converter the app gave the property is composed with <see cref="WallClockInUtc" />. A bare
///         <see cref="DateTime" /> is left as the provider maps it.
///     </para>
///     <para>
///         Where moments were kept as the wall clock before (SQL Server and SQLite until Rask stored them as UTC), each
///         column is marked <see cref="MomentsInUtc.Annotation" />, which the migration snapshot keeps: the first migration added
///         after the change rewrites the column's rows from the wall clock to UTC (<see cref="MomentsInUtc" />), and until
///         it is added the app's start refuses the model as changed since its last migration. A moment inside a JSON
///         document holds its instant too, as text with its Z (<see cref="InstantText" />) since SQLite's JSON writer of a
///         <see cref="DateTime" /> drops it; no migration rewrites a document, so one written before still holds the wall
///         clock, read as a wall-clock time of <see cref="Clock.Zone" /> until its row is saved again.
///     </para>
///     <para>
///         An app that keeps its moments as the wall clock (<see cref="StoredTimes.Local" />, read from
///         <c>AddRask(storedTimes: …)</c> as the model is built) has each moment column stored through
///         <see cref="InstantOnTheWall" /> instead — on PostgreSQL in a <c>timestamp without time zone</c> — and marked for
///         no rewrite: its rows already hold the wall clock.
///         A <see cref="Moment" /> and a column the app marks <c>b.StoredInUtc(…)</c> keep the instant, unmarked too.
///     </para>
/// </remarks>
/// <param name="rewritesWallClock">Whether the provider kept moments as the wall clock before, so a migration rewrites them.</param>
/// <param name="wallColumnType">
///     The column type a moment kept as the wall clock takes, where the provider's own for a <see cref="DateTime" /> holds
///     an instant — PostgreSQL's <c>timestamp without time zone</c>, as its <c>timestamptz</c> refuses a wall-clock time —
///     or null where the provider's own holds the time as it is given.
/// </param>
internal sealed class UtcMomentConvention(bool rewritesWallClock, string? wallColumnType = null) : IModelFinalizingConvention
{
    /// <summary>PostgreSQL's column of a wall-clock time: its <c>timestamptz</c> holds an instant, and refuses anything else.</summary>
    internal const string PostgresWallColumn = "timestamp without time zone";

    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            Store(entityType, entityType.IsMappedToJson());
        }
    }

    private void Store(IConventionTypeBase type, bool json)
    {
        foreach (var property in type.GetDeclaredProperties())
        {
            var held = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
            if (!typeof(Moment).IsAssignableFrom(held) ||
                property.GetValueConverter() is not { ProviderClrType: var stored } converter ||
                stored != typeof(DateTime) ||
                OneValueConverters.StoredAs(converter) is not null)
            {
                continue;
            }

            // A moment inside a JSON document holds its instant too, as text that keeps its Z, but no migration rewrites a
            // document: the wall-clock time one written before holds is read as one, and holds the instant once its row
            // is saved again.
            if (rewritesWallClock && json)
            {
                var inDocument = OneValueConverters.StoringInstantInDocument(converter) ?? converter.ComposeWith(WallClockInUtc.InDocument);
                ((IMutableProperty)property).SetValueConverter(inDocument.ComposeWith(InstantText.Converter));
                continue;
            }

            // A Moment held as it is (Rask's stamps, its own tables) was always the UTC instant, and a column the app marks
            // StoredInUtc already holds it:
            // neither is kept as the wall clock, nor has anything to rewrite.
            var asWritten = held == typeof(Moment) || property.FindAnnotation(MomentsInUtc.StoredInUtc)?.Value is true;
            if (!asWritten && AmbientClock.StoredTimes == StoredTimes.Local)
            {
                var onTheWall = OneValueConverters.StoringWallClock(converter) ?? converter.ComposeWith(InstantOnTheWall.Converter);
                ((IMutableProperty)property).SetValueConverter(onTheWall);
                if (wallColumnType is not null && property.GetColumnType() is null)
                {
                    property.Builder.HasColumnType(wallColumnType);
                }

                continue;
            }

            var instant = OneValueConverters.StoringInstant(converter) ?? converter.ComposeWith(WallClockInUtc.Converter);
            ((IMutableProperty)property).SetValueConverter(instant);
            if (rewritesWallClock && !asWritten)
            {
                property.Builder.HasAnnotation(MomentsInUtc.Annotation, true);
            }
        }

        foreach (var complex in type.GetDeclaredComplexProperties().Select(static c => c.ComplexType))
        {
            Store(complex, json || complex.IsMappedToJson());
        }
    }
}
