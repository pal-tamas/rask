using System.Diagnostics.CodeAnalysis;

namespace Rask;

/// <summary>Whether the host may draw anything of its own (its toasts, its 404) with <c>Rask.Old</c>.</summary>
/// <remarks>
///     <c>Rask.Ui</c>'s targets set the switch to <c>false</c>, with <c>Trim="true"</c>, for an app whose stylesheet imports that kit. The host decides the same at
///     run time from the app's metadata; the trimmer can't read that, and kept the old kit in every browser app. Absent, it is <c>true</c>.
/// </remarks>
internal static class OldKitFeature
{
    internal const string SwitchName = "Rask.Old.IsDrawnByHost";

    [FeatureSwitchDefinition(SwitchName)]
    internal static bool IsDrawnByHost { get; } = !AppContext.TryGetSwitch(SwitchName, out var drawn) || drawn;
}
