namespace Rask.Old;

/// <summary>Flux's <c>flux:header</c>: the bar across the top of the page — a brand, the navigation, the account.</summary>
/// <remarks>
/// A sibling of <see cref="UiSidebar" /> and <see cref="UiMain" /> in the layout grid. Written before the
/// sidebar it runs the full width above it; written after, it sits beside it. It paints nothing of its own:
/// the ground and the border are the call site's classes, as in Flux.
/// </remarks>
public sealed partial class UiHeader : Component
{
    // A header's sides are ui.css's (NATIVE FEEL: Flux's 24px, 32px from lg, or the notch's inset when that is more).
    // A container header leaves them to the box inside it, and keeps only the notch's inset on its own.
    private const string EdgeOnly = "[:where(&)]:pl-[max(0px,env(safe-area-inset-left))] [:where(&)]:pr-[max(0px,env(safe-area-inset-right))]";

    /// <summary>Keeps the header at the top of the viewport while the page scrolls under it.</summary>
    public bool? Sticky { get; set; }

    /// <summary>Holds what is in the header to the container width, centred, while its ground runs edge to edge.</summary>
    public bool? Container { get; set; }

    /// <summary>Classes for the header: its ground, its border.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var header = Header.Attributes(("data-ui-header", ""));
        if (Container == true)
        {
            return header.Class("z-10 min-h-14 [grid-area:header] " + EdgeOnly, Sticky == true ? "sticky top-0" : "", Class)[
                Div.Class("mx-auto flex h-14 w-full items-center px-6 lg:px-8 [:where(&)]:max-w-7xl")[Children ?? []]
            ];
        }

        return header.Class(
            "z-10 [:where(&)]:flex min-h-14 items-center [grid-area:header]",
            Sticky == true ? "sticky top-0" : "",
            Class)[
            Children ?? []
        ];
    }
}
