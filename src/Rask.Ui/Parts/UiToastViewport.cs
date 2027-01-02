namespace Rask;

/// <summary>shadcn's <c>ToastViewport</c>: the corner the toasts stand in. The browser lays them behind each other and opens them out under the pointer.</summary>
public sealed partial class UiToastViewport : UiBlock
{
    // Shown over everything, a dialog too, while it has a toast; the runtime opens and shuts it (rask-hooks/toaster.ts).
    private static HTMLDivElement Viewport(HTMLDivElement viewport) => viewport.Popover(Rask.Core.Popover.Manual).TabIndex(-1).Style(ToasterScope.Here?.Across)
        .Aria(Pairs.Of(("label", RaskStrings.Get(RaskString.ToastRegion, "Notifications")), ("live", "polite"), ("atomic", "false"), ("relevant", "additions text")))
        .Data(Pairs.Of(Pairs.When(ToasterScope.Here?.Stands is not null, "position", ToasterScope.Here?.Stands), ("rask-toaster", (ToasterScope.Here?.Limit ?? 3).ToString(CultureInfo.InvariantCulture)), ("rask-dismiss-scope", "")));
}
