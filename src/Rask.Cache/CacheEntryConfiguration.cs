using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Background;
using Rask.Data;
using Rask.Values;

namespace Rask.Caching;

/// <summary>The EF Core mapping for <see cref="CacheEntry"/>.</summary>
public sealed class CacheEntryConfiguration : IEntityTypeConfiguration<CacheEntry>
{
    /// <summary>How often expired entries are pruned, unless <c>Rask:Jobs:Prune:CacheEntry:Every</c> says otherwise.</summary>
    internal static readonly TimeSpan PruneEvery = TimeSpan.FromMinutes(5);

    /// <inheritdoc/>
    public void Configure(EntityTypeBuilder<CacheEntry> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        ValueObjectColumn.MapStamps(builder);
        // Not versioned and never soft-deleted, mapped with or without ApplyRaskConventions.
        builder.Ignore(x => x.Version);
        builder.Ignore(x => x.DeletedAt);
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Key).IsRequired().HasMaxLength(512);
        // The key is still what identifies an entry, and still what a second writer collides with — as a
        // unique index rather than as the primary key.
        builder.HasIndex(x => x.Key).IsUnique();
        builder.Property(x => x.Value).IsRequired();
        // Rask's own moments: each stored as the UTC instant it holds, on any context.
        ValueObjectColumn.MapTimestamp(builder.Property(x => x.ExpiresAt));
        ValueObjectColumn.MapTimestamp(builder.Property(x => x.AbsoluteExpiration));
        // Drives the prune and the "is this row still fresh?" read filter.
        builder.HasIndex(x => x.ExpiresAt);

        // Reads renew and lazily evict entries; this is the backstop for the ones never read again: every expired row,
        // every 5 minutes (Prune:CacheEntry), a batch at a time.
        builder.Prune(x => x.ExpiresAt <= Timestamp.Now).Every(PruneEvery);
    }
}
