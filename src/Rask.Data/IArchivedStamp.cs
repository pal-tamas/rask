using Rask.Values;

namespace Rask.Data;

/// <summary>The <c>ArchivedAt</c> an entity holds, which Rask sets: a child's <c>Archive()</c>, an aggregate's generated entry.</summary>
internal interface IArchivedStamp
{
    /// <summary>When the row was archived, or <see langword="null" /> while it is in use.</summary>
    Timestamp? ArchivedAt { get; set; }
}
