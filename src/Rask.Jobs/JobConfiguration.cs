using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;
using Rask.Values;

namespace Rask.Jobs;

/// <summary>The EF Core mapping for <see cref="Job"/>.</summary>
public sealed class JobConfiguration : IEntityTypeConfiguration<Job>
{
    /// <summary>How long a job that ran is kept, unless <c>Rask:Jobs:Prune:Job:Keep</c> says otherwise.</summary>
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<Job> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Not versioned, mapped with or without ApplyRaskConventions — ignored before the stamps are mapped, so the
        // Version is never mapped and then ignored; it declares no ArchivedAt, so it is never archived.
        builder.Ignore(x => x.Version);
        ValueObjectColumn.MapStamps(builder);
        ConfigureKey(builder);
        builder.Property(x => x.Type).IsRequired().HasMaxLength(512);
        builder.Property(x => x.Payload).IsRequired();
        ConfigureMoments(builder);

        // Unbounded on purpose, and SAID so: an app-wide string length (IRaskModel's Conventions) applies to every column
        // that states none, and would otherwise cut these off.
        foreach (var text in new[] { nameof(Job.Payload), nameof(Job.Error), nameof(Job.UserClaims), nameof(Job.Result) })
        {
            builder.Property(text).Metadata.SetMaxLength(null);
        }

        ConfigureOpenIndexes(builder);
        // Fences the completion write: EF appends `AND ClaimToken = @original` to every tracked update, so
        // an instance whose lease expired mid-job gets a concurrency exception instead of overwriting the
        // outcome of whichever instance now owns the row.
        builder.Property(x => x.ClaimToken).IsConcurrencyToken();

        // A job that ran is history: kept a week, then pruned (Prune:Job, daily at 03:00; Rask:Jobs:Prune:Job:Keep|At|Off).
        // A dead letter has no ProcessedAt, so it stays until an operator retries or deletes it.
        builder.Prune((j, keep) => j.ProcessedAt != null && j.ProcessedAt < Moment.At(Clock.Now - keep), keep: Retention);

        // Mapped EXPLICITLY, and the table is deliberately not IBelongsTo<Tenant>. A partitioned table takes a
        // query filter, and a filter here would hide other tenants' rows from the drain — the runner has to
        // see everybody's work. So the tenant is data on the row, not a partition of the table, and
        // ApplyRaskConventions leaves a tenant somebody mapped themselves alone.
        builder.Property(x => x.TenantId);

        // The lane is data on the row; the claim looks a lane up to see whether it is busy (its index: ConfigureOpenIndexes).
        builder.Property(x => x.Lane).HasMaxLength(256);

        // What refuses a second copy of work that already waits (.UnlessWaiting()), across every host at once.
        // Only a waiting, never-claimed row holds a key — the claim clears it — so no clock is in the predicate.
        // NULLs never collide: SQLite and PostgreSQL treat them as distinct, and SQL Server's provider filters a
        // unique index on a nullable column to `[WaitingKey] IS NOT NULL`, so there it indexes waiting rows alone.
        builder.Property(x => x.WaitingKey).HasMaxLength(JobWaitingKey.Length);
        builder.HasIndex(x => x.WaitingKey).IsUnique();

        // Defaulted in the database too, so a host still on a Rask.Jobs from before Jobs.Run - a blue/green switch runs
        // both - inserts rows that know nothing of the column, and they are ordinary jobs.
        builder.Property(x => x.Awaited).HasDefaultValue(false);

        // Why a job was stopped, as its number: nullable, so a host from before Jobs.Stop inserts rows that were never asked to.
        builder.Property(x => x.Stopped);

        ConfigureWork(builder);
    }

    // The indexes of the claim and of retention. Each holds only the rows its reader asks for, so a job that ends leaves
    // the open ones instead of being rewritten in them.
    private static void ConfigureOpenIndexes(EntityTypeBuilder<Job> builder)
    {
        // Drives the "due, oldest first" claim query, over the OPEN jobs alone (ProcessedAt IS NULL, as the query says):
        // a job that ends leaves the index instead of being rewritten in it, and the index stays as small as the queue.
        // ClaimedUntil is deliberately NOT in the index: in a healthy queue almost every candidate row is unclaimed, so it
        // costs nothing as a residual filter. The claim's read-back rides the primary key (it filters on the same id
        // list), so ClaimToken needs no index either.
        builder.HasIndex(x => new { x.RunAt, x.Id }).Where(x => x.ProcessedAt == null);
        // What retention (Prune:Job) and the dashboard's purge read: the jobs that ended, by when. The one index an
        // ending job is written into; an open job is in none of it.
        builder.HasIndex(x => x.ProcessedAt).Where(x => x.ProcessedAt != null);
        // The lane busy-check looks a lane up among the open jobs alone.
        builder.HasIndex(x => x.Lane).Where(x => x.ProcessedAt == null);
    }

    // Its moments are Rask's own timestamps, each one column holding the UTC instant (StampColumn): mapped here, or
    // EF Core would take a Moment for an entity of its own.
    private static void ConfigureMoments(EntityTypeBuilder<Job> builder)
    {
        ValueObjectColumn.MapMoment(builder.Property(x => x.RunAt));
        ValueObjectColumn.MapMoment(builder.Property(x => x.ProcessedAt));
        ValueObjectColumn.MapMoment(builder.Property(x => x.ClaimedUntil));
        ValueObjectColumn.MapMoment(builder.Property(x => x.StartedAt));
    }

    private static void ConfigureKey(EntityTypeBuilder<Job> builder)
    {
        builder.HasKey(x => x.Id);
        // Made by Rask before the insert (Job.For), never by the store: a version-7 Guid, so the run-order tiebreak below
        // stays the order the jobs were enqueued in, and no identity column or sequence is left for a deploy to fight over.
        builder.Property(x => x.Id).ValueGeneratedNever();
        // A table from before that, numbered by the store, is rebuilt by its next migration: every job kept under an id made
        // from when it was enqueued, a waiting one without its claim — no old instance runs it any more (the migration is
        // exclusive), so the new version runs it again at once (https://rask.sh/docs/guides/data/).
        builder.RebuildsStoreKey(
            nameof(Job.ProcessedAt), nameof(Job.CreatedAt), history: true,
            nameof(Job.ClaimToken), nameof(Job.ClaimedUntil));
    }

    // What its enqueuer watches and who else does, how far along it is and how it ended — every column added since #1293.
    private static void ConfigureWork(EntityTypeBuilder<Job> builder)
    {
        // What its enqueuer watches (.Shown) and how far along it is (Jobs.Report): nullable, so a host from before them
        // inserts rows nobody watches. The bell reads one user's rows, running or lately ended, on the index beside them —
        // which holds the noticed jobs alone (the bell asks for Notice != null), so a job nobody watches, the most of them,
        // is in none of the bell's indexes and ending it writes to neither.
        builder.Property(x => x.Notice).HasMaxLength(JobNotice.MaxTitle);
        builder.Property(x => x.Progress).HasMaxLength(JobNotice.MaxProgress);
        builder.Property(x => x.Done);
        builder.Property(x => x.Of);
        builder.HasIndex(x => new { x.UserId, x.ProcessedAt }).Where(x => x.Notice != null);

        // Who else sees it (.ByTenant()), the batch it came in (Jobs.Enqueue(jobs)) and how its handler said it ended
        // (Jobs.Warn/Refuse/Note): defaulted or nullable, so a host from before them inserts rows its enqueuer alone watches,
        // on their own, ended as they always did. A colleague's bell reads the tenant's shared rows on the index beside them.
        builder.Property(x => x.Shared).HasDefaultValue(false);
        builder.Property(x => x.Batch);
        builder.Property(x => x.Outcome);
        builder.Property(x => x.Detail).HasMaxLength(JobNotice.MaxDetail);
        builder.HasIndex(x => new { x.TenantId, x.ProcessedAt }).Where(x => x.Notice != null);

        // What a deploy waits out (.Uninterruptible()): defaulted, so a host from before it inserts rows a deploy may cut.
        builder.Property(x => x.Uninterruptible).HasDefaultValue(false);
    }
}
