namespace Rask.Batteries.Generators;

/// <summary>How the app's code says it stores moments: <c>Rask.StoredTimes</c>'s values, and one the generator cannot read.</summary>
internal enum DesignTimeStoredTimes
{
    /// <summary>As the UTC instant: <c>StoredTimes.Utc</c>.</summary>
    Utc = 0,

    /// <summary>As the wall clock of the app's zone: <c>StoredTimes.Local</c>.</summary>
    Local = 1,

    /// <summary>By an expression only the running app can evaluate, or two different constants.</summary>
    Unknown = -1,

    /// <summary>No choice in the code: appsettings.json's <c>Rask:StoredTimes</c> decides, as it does for the running app.</summary>
    Unset = -2,
}
