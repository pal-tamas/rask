using System.Runtime.CompilerServices;
using Rask.Cqrs;
using Rask.Jobs;

namespace Rask;

/// <summary>
///     Hands a <see cref="WorkReported" /> to every bell and list on an open page, whose rows query reads again on it
///     (<c>.On&lt;WorkReported&gt;()</c>) — the registration the generator writes for an app's components, which this
///     assembly's own do not get.
/// </summary>
internal static class UiWorkListening
{
    // CA2255 warns that a module initializer in a library surprises its consumer. The table of which component hears which
    // event is filled from module initializers for every app component, and these two are no different: it must be there
    // before either mounts, and nothing the app calls could fill it in time.
#pragma warning disable CA2255
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register() => CqrsRegistry.ReplaceListeners(
        typeof(UiWorkListening),
        [
            (typeof(UiWorkNotices), typeof(WorkReported), static (component, e) => ((Component)component).ReloadOn(e)),
            (typeof(UiWorkList), typeof(WorkReported), static (component, e) => ((Component)component).ReloadOn(e)),
        ]);
}
