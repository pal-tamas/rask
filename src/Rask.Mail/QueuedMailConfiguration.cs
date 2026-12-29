using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;
using Rask.Jobs;
using Rask.Values;

namespace Rask.Mailing;

/// <summary>The EF Core mapping for <see cref="QueuedMail"/>.</summary>
public sealed class QueuedMailConfiguration : IEntityTypeConfiguration<QueuedMail>
{
    /// <summary>How long a sent mail is kept, unless <c>Rask:Jobs:Prune:QueuedMail:Keep</c> says otherwise.</summary>
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<QueuedMail> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Not versioned, mapped with or without ApplyRaskConventions — ignored before the stamps are mapped, so the
        // Version is never mapped and then ignored; it declares no ArchivedAt, so it is never archived.
        builder.Ignore(x => x.Version);
        ValueObjectColumn.MapStamps(builder);
        builder.HasKey(x => x.Id);
        // Made by Rask before the insert (QueuedMail.For), never by the store: a version-7 Guid, so "oldest first" stays the order
        // the rows were written in, and no identity column or sequence is left for a deploy to fight over.
        builder.Property(x => x.Id).ValueGeneratedNever();
        // A table from before that is rebuilt by its next migration: every mail kept, a waiting one without its claim so the
        // new version sends it (https://rask.sh/docs/guides/data/).
        builder.RebuildsStoreKey(
            nameof(QueuedMail.ProcessedAt), nameof(QueuedMail.CreatedAt), history: true,
            nameof(QueuedMail.ClaimToken), nameof(QueuedMail.ClaimedUntil));
        builder.Property(x => x.From).IsRequired();
        builder.Property(x => x.To).IsRequired();
        builder.Property(x => x.Subject).IsRequired();
        // Rask's own moments: each stored as the UTC instant it holds, on any context.
        ValueObjectColumn.MapMoment(builder.Property(x => x.RunAt));
        ValueObjectColumn.MapMoment(builder.Property(x => x.ProcessedAt));
        ValueObjectColumn.MapMoment(builder.Property(x => x.ClaimedUntil));

        // Unbounded on purpose, and SAID so: an app-wide string length (IRaskModel's Conventions) applies to every column
        // that states none, and would otherwise cut these off.
        foreach (var text in new[] { nameof(QueuedMail.From), nameof(QueuedMail.To), nameof(QueuedMail.Cc), nameof(QueuedMail.Bcc), nameof(QueuedMail.ReplyTo), nameof(QueuedMail.Subject), nameof(QueuedMail.TextBody), nameof(QueuedMail.HtmlBody), nameof(QueuedMail.Attachments), nameof(QueuedMail.Error) })
        {
            builder.Property(text).Metadata.SetMaxLength(null);
        }

        // Drives the "due, oldest first" claim query. ClaimedUntil stays out of it: in a healthy queue
        // almost every candidate row is unclaimed, so it costs nothing as a residual filter, and a
        // filtered index would need provider-specific SQL.
        builder.HasIndex(x => new { x.ProcessedAt, x.RunAt, x.Id });
        // Fences the completion write — see Job.ClaimToken for why.
        builder.Property(x => x.ClaimToken).IsConcurrencyToken();

        // Mapped EXPLICITLY, and the table is deliberately not IBelongsTo<Tenant>. A partitioned table takes a
        // query filter, and a filter here would hide other tenants' rows from the drain — the runner has to
        // see everybody's work. So the tenant is data on the row, not a partition of the table, and
        // ApplyRaskConventions leaves a tenant somebody mapped themselves alone.
        builder.Property(x => x.TenantId);

        // A sent mail is kept a month — long enough to answer "did it go out?" — then pruned (Prune:QueuedMail, daily at
        // 03:00). A dead letter has no ProcessedAt, so it stays until an operator retries or deletes it.
        builder.Prune((m, keep) => m.ProcessedAt != null && m.ProcessedAt < Moment.At(Clock.Now - keep), keep: Retention);
    }
}
