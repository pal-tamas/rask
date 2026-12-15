using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Core;

/// <summary>
///     The app's own classes a page or a component asks for in its constructor, registered for it: an app writes
///     <c>public sealed partial class OpsPage(OpsStats stats) : Component</c> and its <c>Program.cs</c> says nothing about
///     <c>OpsStats</c>.
/// </summary>
/// <remarks>
///     <para>
///         Filled at module load by the <c>[ModuleInitializer]</c> the component generator writes into every assembly with
///         such a constructor — one group per assembly, keyed by its generated type, so running it again replaces that
///         assembly's set instead of adding to it. Every entry is a closed generic <c>TryAddScoped&lt;T&gt;</c>, so nothing
///         is scanned, and a trimmed or AOT publish keeps each class's constructors.
///     </para>
///     <para>
///         Applied by the host after everything <c>Program.cs</c> said — <c>AddRask</c> on the server, the container build
///         in the browser and the prerender — with <c>TryAdd</c>, so a registration the app wrote itself is the one used.
///     </para>
///     <para>Public only so generated code can call it; an application does not.</para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class AppServiceRegistry
{
    private static readonly Lock _lock = new();
    private static readonly List<(object Key, Action<IServiceCollection> Register)> _groups = [];

    /// <summary>Installs <paramref name="register" /> as the complete set owned by <paramref name="groupKey" />.</summary>
    /// <param name="groupKey">The generated type of the assembly the set comes from; compared by reference.</param>
    /// <param name="register">Adds the assembly's classes to a service collection, each with <c>TryAddScoped</c>.</param>
    public static void Replace(object groupKey, Action<IServiceCollection> register)
    {
        ArgumentNullException.ThrowIfNull(groupKey);
        ArgumentNullException.ThrowIfNull(register);
        lock (_lock)
        {
            var at = _groups.FindIndex(g => ReferenceEquals(g.Key, groupKey));
            if (at < 0)
            {
                _groups.Add((groupKey, register));
            }
            else
            {
                _groups[at] = (groupKey, register);
            }
        }
    }

    /// <summary>Adds every registered class to <paramref name="services" />; one the app registered itself is kept.</summary>
    internal static void AddTo(IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        Action<IServiceCollection>[] registers;
        lock (_lock)
        {
            registers = [.. _groups.Select(static g => g.Register)];
        }

        foreach (var register in registers)
        {
            register(services);
        }
    }
}
