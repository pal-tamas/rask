using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;
using Rask.Jobs;
using Rask.Values;

namespace Rask.WebPush;

internal sealed class PushSubscriberConfiguration : IEntityTypeConfiguration<PushSubscriber>
{
    public void Configure(EntityTypeBuilder<PushSubscriber> entity)
    {
        // Not versioned, mapped with or without ApplyRaskConventions — ignored before the stamps are mapped, so the
        // Version is never mapped and then ignored; it declares no ArchivedAt, so it is never archived.
        entity.Ignore(s => s.Version);
        ValueObjectColumn.MapStamps(entity);

        entity.HasKey(s => s.Id);
        entity.Property(s => s.Endpoint).HasMaxLength(2048).IsRequired();
        entity.Property(s => s.P256dh).HasMaxLength(512).IsRequired();
        entity.Property(s => s.Auth).HasMaxLength(512).IsRequired();
        entity.HasIndex(s => s.Endpoint).IsUnique();
        entity.HasIndex(s => s.UserId);
        entity.Ignore(s => s.Subscription);
        // Rask's own moment: stored as the UTC instant it holds, on any context.
        ValueObjectColumn.MapMoment(entity.Property(s => s.ExpiresAt));
        ValueObjectColumn.MapMoment(entity.Property(s => s.RefusedAt));

        // A subscription the push service refused, or one past the expiry its browser gave, can never be sent to again:
        // deleted daily at 03:00 (Prune:PushSubscriber; Rask:Jobs:Prune:PushSubscriber:Keep|At|Off).
        entity.Prune(
            (s, keep) => s.RefusedAt < Moment.At(Clock.Now - keep) || s.ExpiresAt < Moment.At(Clock.Now - keep),
            keep: TimeSpan.Zero);
        // Mapped explicitly, and the table is deliberately not IBelongsTo<Tenant>: a broadcast from a background
        // job has no tenant to filter by. The tenant is data on the row.
        entity.Property(s => s.TenantId);
    }
}
