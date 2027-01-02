namespace Rask.Site.Kit;

/// <summary>A part of a page of the kit, in the order the page has it.</summary>
/// <param name="At">Where it begins in the page's Markdown.</param>
internal abstract record KitSegment(int At);
