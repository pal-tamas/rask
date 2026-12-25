namespace Rask.DevTools.Tests;

/// <summary>
///     The test classes that start a Development host with the devtools attached.
/// </summary>
/// <remarks>
///     Such a host carries its own probe in each of its requests' flows (<c>RaskDevToolsHook.Probe</c>), so two never
///     report into each other's; they still share one collection that never runs alongside itself, for what else a
///     Development host sets for the process (the path base, the dev session).
/// </remarks>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DevToolsHookCollection
{
    /// <summary>The collection's name, as the member classes' <c>[Collection]</c> attributes spell it.</summary>
    public const string Name = "RaskDevToolsHook (process-wide)";
}
