using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Auth;
using Rask.Outbox;

namespace Rask.Providers.E2E.Tests;

/// <summary>An event waiting to be published, as Rask 0.24.1-alpha.0.3167 mapped it: with a CreatedAt, never null.</summary>
public sealed class OutboxRowBefore
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Type { get; set; } = "";

    public string? Handler { get; set; }

    public string? Stream { get; set; }

    public Moment? NextAttemptAt { get; set; }

    public string Payload { get; set; } = "";

    public Moment OccurredAt { get; set; } = Moment.Now;

    public Moment? ProcessedAt { get; set; }

    public int Attempts { get; set; }

    public string? Error { get; set; }

    public Guid? ClaimToken { get; set; }

    public Moment? ClaimedUntil { get; set; }

    public Guid? UserId { get; set; }

    public Guid? TenantId { get; set; }

    public Moment CreatedAt { get; set; } = Moment.Now;

    public Moment UpdatedAt { get; set; } = Moment.Now;
}

/// <summary>A queued job as 3167 mapped it.</summary>
public sealed class JobRowBefore
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Type { get; set; } = "";

    public string Payload { get; set; } = "";

    public Moment RunAt { get; set; } = Moment.Now;

    public Moment? ProcessedAt { get; set; }

    public int Attempts { get; set; }

    public string? Error { get; set; }

    public Guid? ClaimToken { get; set; }

    public Moment? ClaimedUntil { get; set; }

    public Guid? UserId { get; set; }

    public Guid? TenantId { get; set; }

    public string? UserClaims { get; set; }

    public string? Lane { get; set; }

    public string? WaitingKey { get; set; }

    public bool Awaited { get; set; }

    public string? Result { get; set; }

    public JobStop? Stopped { get; set; }

    public Moment? StartedAt { get; set; }

    public string? Notice { get; set; }

    public string? Progress { get; set; }

    public int? Done { get; set; }

    public int? Of { get; set; }

    public bool Shared { get; set; }

    public Guid? Batch { get; set; }

    public WorkState? Outcome { get; set; }

    public string? Detail { get; set; }

    public bool Uninterruptible { get; set; }

    public Moment CreatedAt { get; set; } = Moment.Now;

    public Moment UpdatedAt { get; set; } = Moment.Now;
}

/// <summary>A recurring job's bookkeeping as 3167 mapped it.</summary>
public sealed class RecurringRowBefore
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string Name { get; set; } = "";

    public Moment? LastEnqueuedAt { get; set; }

    public Moment CreatedAt { get; set; } = Moment.Now;

    public Moment UpdatedAt { get; set; } = Moment.Now;
}

/// <summary>A signed-in device as 3167 mapped it: ended by a stamp, which hides the row; a Version from 0 it never moves.</summary>
public sealed class SessionRowBefore
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UserId { get; set; }

    public string? IpAddress { get; set; }

    public string? UserAgent { get; set; }

    public Moment LastSeenAt { get; set; } = Moment.Now;

    public Moment ExpiresAt { get; set; } = Moment.Now;

    public bool Persistent { get; set; }

    public Guid? ActingInTenant { get; set; }

    public Moment CreatedAt { get; set; } = Moment.Now;

    public Moment UpdatedAt { get; set; } = Moment.Now;

    public Moment? DeletedAt { get; set; }

    public int Version { get; set; }
}

/// <summary>A passkey as 3167 mapped it.</summary>
public sealed class PasskeyRowBefore
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UserId { get; set; }

    public byte[] CredentialId { get; set; } = [];

    public byte[] PublicKey { get; set; } = [];

    public string Name { get; set; } = "";

    public bool BackedUp { get; set; }

    public Moment? LastUsedAt { get; set; }

    public int Algorithm { get; set; }

    public uint SignCount { get; set; }

    public string? Transports { get; set; }

    public Moment CreatedAt { get; set; } = Moment.Now;

    public Moment UpdatedAt { get; set; } = Moment.Now;

    public Moment? DeletedAt { get; set; }

    public int Version { get; set; }
}

/// <summary>Rask's own tables, as the two releases map them.</summary>
internal static class RaskTables
{
    public const string Schema = "rask_overlap_tables";

    public static void Before(ModelBuilder modelBuilder, bool sqlite)
    {
        modelBuilder.HasDefaultSchema(sqlite ? null : Schema);
        modelBuilder.Entity<OutboxRowBefore>(b =>
        {
            b.ToTable("outbox_messages");
            b.Property(m => m.Type).HasMaxLength(512);
            b.Property(m => m.Handler).HasMaxLength(1024);
            b.Property(m => m.Stream).HasMaxLength(400);
            b.Property(m => m.ClaimToken).IsConcurrencyToken();
            b.HasIndex(m => new { m.ProcessedAt, m.Id });
            b.HasIndex(m => new { m.Stream, m.ProcessedAt });
            Moments(b, m => m.NextAttemptAt, m => m.OccurredAt, m => m.ProcessedAt, m => m.ClaimedUntil, m => m.CreatedAt, m => m.UpdatedAt);
        });
        modelBuilder.Entity<JobRowBefore>(b =>
        {
            b.ToTable("jobs");
            b.Property(j => j.Type).HasMaxLength(512);
            b.Property(j => j.Lane).HasMaxLength(256);
            b.Property(j => j.WaitingKey).HasMaxLength(64);
            b.Property(j => j.Notice).HasMaxLength(256);
            b.Property(j => j.Progress).HasMaxLength(1024);
            b.Property(j => j.Detail).HasMaxLength(1024);
            b.Property(j => j.Awaited).HasDefaultValue(false);
            b.Property(j => j.Shared).HasDefaultValue(false);
            b.Property(j => j.Uninterruptible).HasDefaultValue(false);
            b.Property(j => j.ClaimToken).IsConcurrencyToken();
            b.HasIndex(j => j.WaitingKey).IsUnique();
            Moments(b, j => j.RunAt, j => j.ProcessedAt, j => j.ClaimedUntil, j => j.StartedAt, j => j.CreatedAt, j => j.UpdatedAt);
        });
        modelBuilder.Entity<RecurringRowBefore>(b =>
        {
            b.ToTable("recurring_job_states");
            b.Property(r => r.Name).HasMaxLength(200);
            b.HasIndex(r => r.Name).IsUnique();
            Moments(b, r => r.LastEnqueuedAt, r => r.CreatedAt, r => r.UpdatedAt);
        });
        modelBuilder.Entity<SessionRowBefore>(b =>
        {
            b.ToTable("auth_sessions");
            b.Property(s => s.IpAddress).HasMaxLength(64);
            b.Property(s => s.UserAgent).HasMaxLength(512);
            b.HasIndex(s => s.UserId);
            b.HasQueryFilter(s => s.DeletedAt == null);
            Moments(b, s => s.LastSeenAt, s => s.ExpiresAt, s => s.CreatedAt, s => s.UpdatedAt, s => s.DeletedAt);
        });
        modelBuilder.Entity<PasskeyRowBefore>(b =>
        {
            b.ToTable("auth_passkeys");
            b.Property(p => p.CredentialId).HasMaxLength(1023);
            b.Property(p => p.PublicKey).HasMaxLength(2048);
            b.Property(p => p.Name).HasMaxLength(100);
            b.Property(p => p.Transports).HasMaxLength(128);
            b.HasIndex(p => p.CredentialId).IsUnique();
            b.HasIndex(p => p.UserId);
            b.HasQueryFilter(p => p.DeletedAt == null);
            Moments(b, p => p.LastUsedAt, p => p.CreatedAt, p => p.UpdatedAt, p => p.DeletedAt);
        });
        modelBuilder.ApplyRaskConventions();
    }

    /// <summary>The tables as this release's batteries map them.</summary>
    public static void Now(ModelBuilder modelBuilder, bool sqlite)
    {
        modelBuilder.HasDefaultSchema(sqlite ? null : Schema);
        modelBuilder.AddRaskOutbox();
        modelBuilder.AddRaskJobs();
        modelBuilder.Entity<Session>(AuthModelBuilderExtensions.MapSession);
        modelBuilder.Entity<Passkey>(AuthModelBuilderExtensions.MapPasskey);
    }

    private static void Moments<TRow>(EntityTypeBuilder<TRow> entity, params System.Linq.Expressions.Expression<Func<TRow, Moment?>>[] members)
        where TRow : class
    {
        foreach (var member in members)
        {
            ValueObjectColumn.MapMoment(entity.Property(member));
        }
    }
}

/// <summary>Rask's tables under 3167.</summary>
public sealed class RaskTablesBeforeContext(DbContextOptions<RaskTablesBeforeContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => RaskTables.Before(modelBuilder, Database.IsSqlite());
}

/// <summary>Rask's tables now, scaffolding over 3167's snapshot.</summary>
public sealed class RaskTablesExpandContext(DbContextOptions<RaskTablesExpandContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => RaskTables.Now(modelBuilder, Database.IsSqlite());
}

/// <summary>Rask's tables now, as an app on that migration runs them.</summary>
public sealed class RaskTablesNowContext(DbContextOptions<RaskTablesNowContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => RaskTables.Now(modelBuilder, Database.IsSqlite());
}
