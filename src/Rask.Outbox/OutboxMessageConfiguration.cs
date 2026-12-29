using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;
using Rask.Jobs;
using Rask.Values;

namespace Rask.Outbox;

/// <summary>The EF Core mapping for <see cref="OutboxMessage"/>.</summary>
public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    /// <summary>How long a published message is kept, unless <c>Rask:Jobs:Prune:OutboxMessage:Keep</c> says otherwise.</summary>
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        // Not versioned, mapped with or without ApplyRaskConventions — ignored before the stamps are mapped, so the
        // Version is never mapped and then ignored; it declares no ArchivedAt, so it is never archived.
        builder.Ignore(x => x.Version);
        ValueObjectColumn.MapStamps(builder);

        builder.HasKey(x => x.Id);
        // Made by Rask before the insert (OutboxMessage.For), never by the store: a version-7 Guid, so "oldest first" stays the order
        // the rows were written in, and no identity column or sequence is left for a deploy to fight over.
        builder.Property(x => x.Id).ValueGeneratedNever();
        // A table from before that is rebuilt by its next migration: a waiting message is carried over under an id made from
        // when it occurred, its claim released so the new version publishes it; the processed ones are history and are not
        // carried over, so no MessageId a partner has seen is handed out again (https://rask.sh/docs/guides/data/).
        builder.RebuildsStoreKey(
            nameof(OutboxMessage.ProcessedAt), nameof(OutboxMessage.OccurredAt), history: false,
            nameof(OutboxMessage.ClaimToken), nameof(OutboxMessage.ClaimedUntil));
        builder.Property(x => x.Type).IsRequired().HasMaxLength(512);
        builder.Property(x => x.Handler).HasMaxLength(1024);
        builder.Property(x => x.Payload).IsRequired();

        // Short enough for an index on every provider (SQL Server's key is 900 bytes): an aggregate's type and key.
        builder.Property(x => x.Stream).HasMaxLength(OutboxMessage.MaxStreamLength);
        ValueObjectColumn.MapMoment(builder.Property(x => x.NextAttemptAt));
        // Rask's own moments: each stored as the UTC instant it holds, on any context.
        ValueObjectColumn.MapMoment(builder.Property(x => x.OccurredAt));
        ValueObjectColumn.MapMoment(builder.Property(x => x.ProcessedAt));

        // A published message is history, and a busy app writes them faster than anyone reads them: kept a week, then
        // pruned (Prune:OutboxMessage, daily at 03:00). A dead letter has no ProcessedAt, so it is never pruned.
        builder.Prune((m, keep) => m.ProcessedAt != null && m.ProcessedAt < Moment.At(Clock.Now - keep), keep: Retention);
        ValueObjectColumn.MapMoment(builder.Property(x => x.ClaimedUntil));

        // Unbounded on purpose, and SAID so: an app-wide string length (IRaskModel's Conventions) applies to every column
        // that states none, and would otherwise cut these off.
        foreach (var text in new[] { nameof(OutboxMessage.Payload), nameof(OutboxMessage.Error) })
        {
            builder.Property(text).Metadata.SetMaxLength(null);
        }

        // Drives the "oldest unprocessed first" poll query. ClaimedUntil stays out of it: in a healthy
        // outbox almost every candidate row is unclaimed, so it costs nothing as a residual filter, and a
        // filtered index would need provider-specific SQL.
        builder.HasIndex(x => new { x.ProcessedAt, x.Id });

        // Drives the per-aggregate order: "an older row of this stream still waits".
        builder.HasIndex(x => new { x.Stream, x.ProcessedAt });
        // Fences the completion write — see Job.ClaimToken for why.
        builder.Property(x => x.ClaimToken).IsConcurrencyToken();

        // Mapped EXPLICITLY, and the table is deliberately not IBelongsTo<Tenant>. A partitioned table takes a
        // query filter, and a filter here would hide other tenants' rows from the drain — the processor has
        // to see everybody's work. So the tenant is data on the row, not a partition of the table, and
        // ApplyRaskConventions leaves a tenant somebody mapped themselves alone.
        builder.Property(x => x.TenantId);
    }
}
