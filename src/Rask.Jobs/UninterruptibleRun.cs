using System.ComponentModel;
using Rask.Values;

namespace Rask.Background;

/// <summary>One uninterruptible job at work: its row, its kind, its lane and when its run started.</summary>
/// <param name="Id">The job's row.</param>
/// <param name="Type">Its registered kind.</param>
/// <param name="Lane">Its lane, or null for the default one.</param>
/// <param name="StartedAt">When its run started (UTC).</param>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed record UninterruptibleRun(Guid Id, string Type, string? Lane, Timestamp? StartedAt);
