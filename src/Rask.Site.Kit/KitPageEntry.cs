namespace Rask.Site.Kit;

/// <summary>A page of the kit.</summary>
/// <param name="Address">Its name in an address: <c>alert-dialog</c>.</param>
/// <param name="Title">What it is called.</param>
/// <param name="Description">What the component is, in shadcn's sentence.</param>
/// <param name="Headings">Its sections, each with the id a link goes to.</param>
public sealed record KitPageEntry(string Address, string Title, string Description, IReadOnlyList<KitHeading> Headings)
{
    /// <summary>Its examples in the order the page has them, so that the app draws the page without reading its Markdown.</summary>
    public IReadOnlyList<KitExampleEntry> Examples { get; init; } = [];

    /// <summary>The stretches of text between its examples that have nothing in them, counted from 0 before the first example: the app draws none of them.</summary>
    public IReadOnlyList<int> EmptyGaps { get; init; } = [];

    /// <summary>What the menu has it under.</summary>
    public string Group { get; init; } = "Components";

    /// <summary>Whether it is a component's, and not one of what holds for all of them.</summary>
    public bool IsComponent => string.Equals(Group, "Components", StringComparison.Ordinal);

    /// <summary>The title of a search result, in the 53 characters it shows.</summary>
    public required string SearchTitle { get; init; }

    /// <summary>What a search result says under it, in 110 to 160.</summary>
    public required string SearchDescription { get; init; }
}
