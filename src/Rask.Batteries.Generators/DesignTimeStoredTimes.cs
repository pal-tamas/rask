namespace Rask.Batteries.Generators;

/// <summary>How the app's code says it stores moments: <c>Rask.StoredTimes</c>'s values, and one the generator cannot read.</summary>
internal enum DesignTimeStoredTimes
{
    /// <summary>As the UTC instant: <c>StoredTimes.Utc</c>, or no choice at all.</summary>
    Utc = 0,

    /// <summary>As the wall clock of the app's zone: <c>StoredTimes.Local</c>.</summary>
    Local = 1,

    /// <summary>By an expression only the running app can evaluate, or two different constants.</summary>
    Unknown = -1,
}
