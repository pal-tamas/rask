using System.ComponentModel;
using Rask.Cqrs;

namespace Rask.Jobs;

/// <summary>What a handler's <see cref="JobAttribute" /> declared, as generated code hands it to Rask.Jobs.</summary>
/// <param name="lane">The lane, read off the event; null for none.</param>
/// <param name="tenantLane">Whether the lane is the raising tenant's.</param>
/// <param name="key">The key that makes a second one wait for nothing, read off the event; null to enqueue every one.</param>
/// <param name="uninterruptible">Whether a deploy waits for a running one.</param>
/// <remarks>Public only so generated code can make one; an application does not.</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class JobRoute(Func<IEvent, string>? lane, bool tenantLane, Func<IEvent, string>? key, bool uninterruptible)
{
    /// <summary>The lane, read off the event; null for none.</summary>
    public Func<IEvent, string>? Lane { get; } = lane;

    /// <summary>Whether the lane is the tenant's the event was raised for.</summary>
    public bool TenantLane { get; } = tenantLane;

    /// <summary>The key, read off the event; null to enqueue every one.</summary>
    public Func<IEvent, string>? Key { get; } = key;

    /// <summary>Whether a deploy waits for a running one.</summary>
    public bool Uninterruptible { get; } = uninterruptible;
}
