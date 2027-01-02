namespace Rask.Data;

/// <summary>
///     Registered by Rask.Jobs: the app has a job processor to run what <c>b.Prune(…)</c> declares. Without it a declared
///     prune fails the boot (<see cref="ProviderFeatureCheck{TContext}" />) instead of never running.
/// </summary>
#pragma warning disable S2094 // a DI marker: its registration IS the statement, and a service type needs a class
internal sealed class PruneRunner;
#pragma warning restore S2094
