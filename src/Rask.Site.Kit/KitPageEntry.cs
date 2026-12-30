namespace Rask.Site.Kit;

/// <summary>A page of the kit.</summary>
/// <param name="Address">Its name in an address: <c>alert-dialog</c>.</param>
/// <param name="Title">What it is called.</param>
/// <param name="Description">What the component is, in shadcn's sentence.</param>
/// <param name="Headings">Its sections, each with the id a link goes to.</param>
public sealed record KitPageEntry(string Address, string Title, string Description, IReadOnlyList<KitHeading> Headings);
