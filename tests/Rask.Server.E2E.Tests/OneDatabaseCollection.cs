namespace Rask.Server.E2E.Tests;

/// <summary>
///     The suites that open a database of their own with <c>Db.Configure</c>, which is one for the process: run beside each
///     other, one read the other's tables. One after another, and beside every suite that opens none.
/// </summary>
[CollectionDefinition(Name)]
public sealed class OneDatabaseCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "One database";
}
