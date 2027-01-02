namespace Rask.Batteries.Generators;

/// <summary>What one parameter of an <c>[OffThread]</c> method is to the worker.</summary>
internal enum OffThreadRole
{
    /// <summary>Carried across in the call's wire encoding.</summary>
    Carried,

    /// <summary>A service the worker has of its own — an <c>HttpClient</c>, a logger — resolved there.</summary>
    Service,

    /// <summary>The trailing <c>CancellationToken</c>: the call's cancellation, never carried.</summary>
    Cancellation,
}
