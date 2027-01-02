namespace Rask.Site.Kit;

/// <summary>An example over its code; what it holds is what stands in its folded part in place of <see cref="Code" />, where the app has the code elsewhere. One that fills a page of its own stands in a frame of the page at <c>View</c>.</summary>
public sealed partial class KitExample : Component
{
    public required string Name { get; set; }

    public string? Code { get; set; }

    /// <summary>How high its box is and how wide what stands in it, where shadcn's page says so: <c>min-h-96</c>, <c>*:max-w-xs</c>.</summary>
    public string? Room { get; set; }

    /// <summary>The address of the example alone, for one that needs a window of its own.</summary>
    public string? View { get; set; }

    private string? Least => Room?.Contains("min-h-", StringComparison.Ordinal) == true ? null : "min-h-72";

    protected override Component? Render() =>
        Div.Class("overflow-hidden rounded-xl border").Data("slot", "example")[
            View is not null
                ? Iframe.Src(View).Title(Name).Class("h-150 w-full").Data("example", Name)
                : Div.Class("flex items-center justify-center p-4 sm:p-10 *:min-w-0", Least, Room).Data(("example", Name), ("rask-unguarded", ""))[KitExampleOf.Name(Name)],
            Details.Class("group border-t")[
                Summary.Class("flex cursor-pointer list-none items-center gap-2 px-4 py-2.5 text-sm text-muted-foreground select-none hover:text-foreground [&::-webkit-details-marker]:hidden")[Lucide.Code.Class("size-4"), "View Code"],
                Code is null ? Children : CodePane.Source(Code).IsUnder()]];
}
