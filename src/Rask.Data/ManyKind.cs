namespace Rask.Data;

/// <summary>How a row of a call over many is judged against what the page showed of it, as one row's own entry is.</summary>
internal enum ManyKind
{
    /// <summary>A step: at the version the page showed (<see cref="ShownWrites" />).</summary>
    Step,

    /// <summary>An archive or a restore: by what the page shows (<see cref="ShownDeletes" />).</summary>
    Press,

    /// <summary>A delete: by what the page shows, and a row gone already is said in a delete's words.</summary>
    Delete,
}
