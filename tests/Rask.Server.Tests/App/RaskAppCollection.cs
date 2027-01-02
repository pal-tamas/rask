namespace Rask.Server.Tests.App;

/// <summary>
/// Serialised on purpose, and only these. Every test in the collection builds a <see cref="RaskApp"/>, and
/// <c>RaskApp.Build</c> touches PROCESS-WIDE state — the model surface's database, the declared user type — so
/// two built at once would see each other's. A collection that disables
/// parallelisation runs alone, and leaves the rest of this suite parallel.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RaskAppCollection
{
    public const string Name = "RaskApp";
}
