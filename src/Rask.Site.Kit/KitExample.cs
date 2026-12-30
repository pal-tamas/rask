namespace Rask.Site.Kit;

/// <summary>An example over its code. One that fills a page of its own stands in a frame of the page at <c>View</c>.</summary>
public sealed partial class KitExample : Component
{
    public required string Name { get; set; }

    public required string Code { get; set; }

    /// <summary>The address of the example alone, for one that needs a window of its own.</summary>
    public string? View { get; set; }

    protected override Component? Render() =>
        Div.Class("overflow-hidden rounded-xl border").Data("example", Name)[
            View is not null
                ? Iframe.Src(View).Title(Name).Class("h-150 w-full")
                : Div.Class("flex min-h-72 items-center justify-center p-4 sm:p-10 *:min-w-0")[KitExampleOf.Name(Name)],
            CodePane.Source(Code).IsUnder()];
}
